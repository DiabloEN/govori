import io
import json
import os
import sys
import time
import wave
from contextlib import contextmanager
from pathlib import Path


RATE = 16_000
API_URL = "https://api.openai.com/v1/audio/transcriptions"


def emit(kind, **data):
    print(json.dumps(dict(kind=kind, **data), ensure_ascii=True), flush=True)


def clock(seconds):
    minutes, seconds = divmod(round(seconds * 100), 6000)
    hours, minutes = divmod(minutes, 60)
    return f"{hours:02}:{minutes:02}:{seconds // 100:02}.{seconds % 100:02}"


def audio_blocks(container, stream, seconds):
    import av
    import numpy as np

    fifo = av.AudioFifo()
    resampler = av.AudioResampler(format="s16", layout="mono", rate=RATE)
    target = RATE * seconds
    window = RATE // 5
    frames = iter(container.decode(stream))
    carry = np.empty(0, dtype=np.int16)

    while True:
        frame = next(frames, None)
        if frame is not None:
            frame.pts = None
        for resampled in resampler.resample(frame):
            resampled.pts = None
            fifo.write(resampled)
            while fifo.samples >= target - carry.size:
                audio = fifo.read(target - carry.size).to_ndarray().reshape(-1)
                if carry.size:
                    audio = np.concatenate((carry, audio))
                # Put the cut in the quietest 200 ms near the nominal boundary.
                tail = audio[-2 * RATE:]
                energy = np.abs(tail.astype(np.int32)).reshape(-1, window).mean(axis=1)
                cut = target - 2 * RATE + (int(energy.argmin()) + 1) * window
                carry = audio[cut:].copy()
                yield audio[:cut]
        if frame is None:
            break
    if fifo.samples:
        carry = np.concatenate((carry, fifo.read(fifo.samples).to_ndarray().reshape(-1)))
    if carry.size:
        yield carry


CUDA_DLLS = (
    "cublasLt64_12.dll", "cublas64_12.dll",
    "cudnn64_9.dll", "cudnn_graph64_9.dll", "cudnn_ops64_9.dll", "cudnn_cnn64_9.dll",
)


def nvidia_devices():
    import ctypes as ct

    system = Path(os.environ.get("SystemRoot", r"C:\Windows")) / "System32"
    driver = ct.WinDLL(str(system / "nvcuda.dll"))

    def check(result):
        if result:
            raise RuntimeError(f"Драйвер CUDA вернул код {result}.")

    check(driver.cuInit(0))
    version, count = ct.c_int(), ct.c_int()
    check(driver.cuDriverGetVersion(ct.byref(version)))
    check(driver.cuDeviceGetCount(ct.byref(count)))
    devices = []
    for index in range(count.value):
        handle, major, minor = ct.c_int(), ct.c_int(), ct.c_int()
        ram, label = ct.c_size_t(), ct.create_string_buffer(256)
        check(driver.cuDeviceGet(ct.byref(handle), index))
        check(driver.cuDeviceGetName(label, len(label), handle))
        check(driver.cuDeviceGetAttribute(ct.byref(major), 75, handle))
        check(driver.cuDeviceGetAttribute(ct.byref(minor), 76, handle))
        check(driver.cuDeviceTotalMem_v2(ct.byref(ram), handle))
        devices.append(dict(name=label.value.decode("utf-8", "replace"), index=index,
                            capability=(major.value, minor.value), mib=ram.value // (1024 * 1024)))
    return version.value, devices


def cuda_library_paths(home, data):
    roots = [Path(home) / "cuda-libs", Path(data) / "cuda-libs"]
    if os.getenv("GOVORI_CUDA_DIR"):
        roots.insert(0, Path(os.environ["GOVORI_CUDA_DIR"]))
    installed = Path(os.environ.get("ProgramFiles", r"C:\Program Files"))
    toolkit = installed / "NVIDIA GPU Computing Toolkit" / "CUDA"
    cudnn = installed / "NVIDIA" / "CUDNN"
    roots.extend(sorted(toolkit.glob("v12.*"), reverse=True))
    roots.extend(sorted(cudnn.glob("v9.*"), reverse=True))
    for name in ("CUDA_PATH", "CUDNN_PATH"):
        if os.getenv(name):
            roots.append(Path(os.environ[name]))

    directories = []
    for root in roots:
        if root.is_dir():
            directories.append(root)
            directories.extend(sorted(root.glob("**/bin/12*"), reverse=True))
            directories.extend(sorted(root.glob("**/bin/x64"), reverse=True))
            directories.extend(sorted(root.glob("**/bin"), reverse=True))
    directories.extend(Path(item.strip('"')) for item in os.environ.get("PATH", "").split(os.pathsep) if item)
    return {dll: next((item / dll for item in directories if item.is_absolute() and (item / dll).is_file()), None)
            for dll in CUDA_DLLS}


@contextmanager
def cuda_libraries(paths):
    import ctypes as ct

    handles = []
    folders = dict.fromkeys(str(item.parent) for item in paths.values())
    previous_path = os.environ.get("PATH", "")
    try:
        for folder in folders:
            handles.append(os.add_dll_directory(folder))
        os.environ["PATH"] = os.pathsep.join([*folders, previous_path])
        libraries = [ct.WinDLL(str(path)) for path in paths.values()]
        yield
    finally:
        os.environ["PATH"] = previous_path
        for handle in reversed(handles):
            handle.close()


def model_files_ready(path):
    return (all((path / item).is_file() for item in ("model.bin", "config.json", "tokenizer.json"))
            and any(path.glob("vocabulary.*")))


def model_location(home, data, name):
    from huggingface_hub import try_to_load_from_cache

    for cache in (Path(home) / "models", Path(data) / "models"):
        location = cache / name
        if model_files_ready(location):
            return str(location)
        found = try_to_load_from_cache(f"Systran/faster-whisper-{name}", "model.bin", cache_dir=str(cache))
        if isinstance(found, str) and model_files_ready(Path(found).parent):
            return str(Path(found).parent)
    return None


def download_whisper(name, cache):
    from huggingface_hub import hf_hub_download, snapshot_download
    from tqdm.std import tqdm

    class WeightsProgress(tqdm):
        def __init__(self, *args, **kwargs):
            kwargs.update(disable=False, mininterval=0.25, file=io.StringIO())
            super().__init__(*args, **kwargs)

        def display(self, msg=None, pos=None):
            emit("download", received=int(self.n), total=int(self.total or 0))

    emit("stage", status=f"Скачиваю Whisper {name}…", activity="download")
    repo = f"Systran/faster-whisper-{name}"
    try:
        weights = Path(hf_hub_download(repo, "model.bin", cache_dir=cache, token=False, tqdm_class=WeightsProgress))
        location = Path(snapshot_download(
            repo, revision=weights.parent.name, cache_dir=cache, token=False,
            allow_patterns=["config.json", "tokenizer.json", "vocabulary.*", "preprocessor_config.json"],
        ))
    except Exception as error:
        raise RuntimeError("Не удалось скачать Whisper. Проверьте интернет и свободное место, затем нажмите «Распознать» ещё раз.") from error

    if not model_files_ready(location):
        raise RuntimeError("Whisper скачался не полностью. Повторите запуск, чтобы докачать файлы.")
    return str(location)


def gpu_status(home, data, paths):
    try:
        driver, devices = nvidia_devices()
    except (OSError, RuntimeError) as error:
        return dict(state="driver", reason="Не удалось запустить драйвер NVIDIA. " +
                    (str(error) if isinstance(error, RuntimeError) else "Установите драйвер для своей видеокарты."))
    if not devices:
        return dict(state="no_device", reason="CUDA-устройство NVIDIA не обнаружено.")
    device = max(devices, key=lambda d: (d["capability"] >= (7, 5), d["mib"], d["capability"]))
    info = dict(device, driver=driver)
    info["capability"] = ".".join(map(str, device["capability"]))
    info["model"] = "large-v3" if device["mib"] >= 7168 else "small"
    if driver < 12000:
        return dict(info, state="driver", reason="Драйвер NVIDIA не поддерживает CUDA 12. Обновите драйвер.")
    missing = [name for name, file in paths.items() if file is None]
    if missing:
        if device["capability"] < (7, 5):
            return dict(info, state="unsupported", reason="Официальный набор CUDA 12 и cuDNN 9 рассчитан на карты с Compute Capability 7.5 и выше.")
        return dict(info, state="missing", reason="Установите CUDA Toolkit 12 и cuDNN 9 для CUDA 12. Не найдены " + ", ".join(missing) + ".")
    try:
        with cuda_libraries(paths):
            import ctranslate2

            available = ctranslate2.get_supported_compute_types("cuda", device["index"])
            preferred = ("float16", "int8_float16", "int8_float32", "float32") if info["model"] == "large-v3" else (
                "int8_float16", "float16", "int8_float32", "float32")
            compute = next(kind for kind in preferred if kind in available)
        cached = model_location(home, data, info["model"]) is not None
        return dict(info, state="ready", compute=compute, cached=cached)
    except (ImportError, OSError, RuntimeError, StopIteration) as error:
        return dict(info, state="broken", reason="CUDA-библиотеки или движок не запустились. " + (str(error) or type(error).__name__))


@contextmanager
def gpu_engine(job):
    home, data = job["home"], job["data"]
    paths = cuda_library_paths(home, data)
    status = gpu_status(home, data, paths)
    if status["state"] != "ready":
        raise RuntimeError(status["reason"])
    name = status["model"]
    model_source = model_location(home, data, name)
    if model_source is None:
        model_source = download_whisper(name, Path(data) / "models")
    emit("stage", status=f"Открываю Whisper {name} на GPU…")
    with cuda_libraries(paths):
        from faster_whisper import BatchedInferencePipeline, WhisperModel

        model = WhisperModel(model_source, device="cuda", device_index=status["index"],
                             compute_type=status["compute"], local_files_only=True)
        yield BatchedInferencePipeline(model=model), 16 if status["mib"] >= 12288 else 4, name


def gpu_text(pipeline, audio, language, offset, batch_size):
    waveform = audio.astype("float32") / 32768.0
    segments, _ = pipeline.transcribe(
        waveform, language=language or None, task="transcribe", batch_size=batch_size,
        vad_filter=True, vad_parameters={"min_silence_duration_ms": 700, "speech_pad_ms": 200},
        condition_on_previous_text=False, beam_size=1, temperature=0.0,
        no_speech_threshold=0.6, log_prob_threshold=-1.0, compression_ratio_threshold=2.4,
    )
    return "\n".join(
        f"[{clock(s.start + offset)} – {clock(s.end + offset)}] {s.text.strip()}"
        for s in segments if s.text.strip()
    )


def api_text(client, audio, language, model):
    import httpx

    wav = io.BytesIO()
    with wave.open(wav, "wb") as handle:
        handle.setparams((1, 2, RATE, 0, "NONE", "not compressed"))
        handle.writeframes(audio.astype("<i2", copy=False).tobytes())

    fields = {"model": model, "response_format": "json"}
    if language:
        fields["languages[]" if model == "gpt-transcribe" else "language"] = language
    for attempt in range(3):
        wav.seek(0)
        try:
            response = client.post(API_URL, data=fields,
                                   files={"file": ("audio.wav", wav, "audio/wav")})
        except httpx.ConnectError as error:
            raise RuntimeError("Не удалось подключиться к OpenAI. Проверьте подключение к сети.") from error
        except httpx.TimeoutException as error:
            raise RuntimeError("OpenAI не ответил вовремя. Можно повторить задание.") from error
        if response.is_success:
            payload = response.json()
            usage = payload.get("usage") or {}
            billed = usage.get("seconds") if usage.get("type") == "duration" else None
            return payload["text"].strip(), billed if isinstance(billed, (int, float)) else len(audio) / RATE
        status = response.status_code
        try:
            code = response.json().get("error", {}).get("code")
        except ValueError:
            code = None
        if status == 401:
            raise RuntimeError("OpenAI отклонил ключ. Проверьте его в настройках приложения.")
        if status == 403:
            raise RuntimeError("OpenAI отказал в доступе. Проверьте права ключа и проекта.")
        if status == 404:
            raise RuntimeError("Модель недоступна. Обновите список моделей в настройках.")
        if code == "insufficient_quota":
            raise RuntimeError("У проекта OpenAI исчерпана квота. Проверьте биллинг и лимиты.")
        if status not in (429, 500, 502, 503, 504) or attempt == 2:
            raise RuntimeError(f"OpenAI вернул ошибку HTTP {status}.")
        time.sleep(2 ** attempt)


def run(job):
    if job.get("action") == "probe":
        emit("probe", **gpu_status(job["home"], job["data"], cuda_library_paths(job["home"], job["data"])))
        emit("done")
        return

    import av

    with av.open(job["path"]) as container:
        if not container.streams.audio:
            raise RuntimeError("В файле нет звуковой дорожки.")
        stream = container.streams.audio[0]
        duration = (float(stream.duration * stream.time_base)
                    if stream.duration and stream.time_base else (container.duration or 0) / av.time_base)

        if job["mode"] == "api":
            import httpx

            with httpx.Client(headers={"Authorization": "Bearer " + job["key"]},
                              timeout=httpx.Timeout(180, connect=15)) as client:
                transcribe(container, stream, duration, job["language"], client=client, model=job["model"])
        else:
            with gpu_engine(job) as (pipeline, batch_size, name):
                transcribe(container, stream, duration, job["language"], pipeline=pipeline,
                           batch_size=batch_size, model=name)


def transcribe(container, stream, duration, language, pipeline=None, client=None, model=None, batch_size=16):
    processed = 0
    billed = 0.0
    for index, audio in enumerate(audio_blocks(container, stream, 120 if client else 180), 1):
        offset = processed / RATE
        processed += len(audio)
        end = processed / RATE
        emit("stage", status=f"Часть {index} · {clock(offset)[:-3]} – {clock(end)[:-3]}")
        if client:
            text, seconds = api_text(client, audio, language, model)
            billed += seconds
            if text:
                text = f"[{clock(offset)} – {clock(end)}] {text}\n"
        else:
            text = gpu_text(pipeline, audio, language, offset, batch_size)
        if text:
            emit("text", value=text)
        emit("progress", value=min(99, int(end * 100 / duration)) if duration > 0 else -1)
    if not processed:
        raise RuntimeError("Звуковая дорожка пуста.")
    emit("done", billedSeconds=billed, model=model)


if __name__ == "__main__":
    try:
        run(json.loads(sys.stdin.readline()))
    except Exception as error:
        emit("error", value=str(error) or type(error).__name__)
        sys.exit(1)
