# <img src="Govori-logo.svg" alt="" width="24" height="24" valign="middle"> ГОВОРИ!

ГОВОРИ! расшифровывает аудио и видео на Windows x64. Перетащите файлы в окно, выберите движок и нажмите **Распознать**. На вкладке **Готовые** можно открыть, скопировать, сохранить или удалить TXT.

## Скачать и запустить

[![Скачать для Windows x64](assets/download-windows.svg)](https://github.com/DiabloEN/govori/releases/latest/download/Govori.exe)
[![Скачать Portable для Windows x64](assets/download-portable.svg)](https://github.com/DiabloEN/govori/releases/latest/download/Govori-Windows-x64.zip)

Если импорт движка на новой системе сообщает об отсутствующей системной DLL, установите [Microsoft Visual C++ Redistributable x64](https://learn.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist).

Установщик и приложение выбирают русский или английский по языку интерфейса Windows. Для остальных языков используется английский. Переключатель **RU / EN** в заголовке окна запоминает выбор.

![Английский интерфейс TALK! с аудиофайлом в очереди](assets/govori-screen.png)

## Два режима

- **OpenAI API** работает с видеокартой любого производителя и на компьютерах со встроенной графикой. Нажмите **Ключ API** и вставьте ключ проекта с доступом к списку моделей и аудиотранскрипциям. Программа показывает доступные модели и приблизительную стоимость задания. Аудио отправляется в OpenAI по частям.
- **NVIDIA GPU** обрабатывает запись на вашем компьютере. Кнопка **Настроить GPU** покажет состояние драйвера и библиотек. Если их не хватает, установите [драйвер NVIDIA](https://www.nvidia.com/en-us/drivers/), [CUDA Toolkit 12.9](https://developer.nvidia.com/cuda-12-9-1-download-archive) и [cuDNN 9 для CUDA 12](https://docs.nvidia.com/cudnn/latest/installation/backend/windows/), затем нажмите **Проверить снова**.

Первое нажатие **Распознать** в режиме NVIDIA GPU скачает подходящую модель Whisper и сразу начнёт распознавание. Окно показывает процент и объём загрузки. Для следующих запусков модель берётся из `%LOCALAPPDATA%\Govori\models`. Источники моделей [Whisper large-v3](https://huggingface.co/Systran/faster-whisper-large-v3) и [Whisper small](https://huggingface.co/Systran/faster-whisper-small).

Программа ищет библиотеки NVIDIA в стандартных папках и в `PATH`. Можно также положить DLL в `cuda-libs` рядом с EXE, в `%LOCALAPPDATA%\Govori\cuda-libs` или указать каталог переменной `GOVORI_CUDA_DIR`. [Compute Capability видеокарт NVIDIA](https://developer.nvidia.com/cuda/gpus)

## Данные

Кнопка **Записать звук** включает микрофон по умолчанию в Windows. В панели записи отображается таймер и кнопка **Остановить запись**. WAV появится во вкладке **Записи**. Там его можно распознать, сохранить копию или удалить корзинкой. Записи хранятся в `%LOCALAPPDATA%\Govori\recordings`.

Очередь, история и записи доступны после перезапуска. Корзинка удаляет только выбранный пункт. Чтобы удалить WAV с микрофона, используйте корзинку именно во вкладке **Записи**. Приложение очищает временные файлы автоматически.

Временное аудио обрабатывается в памяти. Windows шифрует ключ OpenAI для текущего пользователя. Результаты, локальные ссылки на исходные файлы, кэш загруженной модели и защищённый ключ хранятся в `%LOCALAPPDATA%\Govori`. Копии исходных медиа рядом с программой не создаются. Экспортированный TXT хранится там, куда вы его сохранили. Если исходную запись перенесли, при повторном запуске приложение попросит указать её новое расположение.

## Сборка из исходников

Установите Python 3.14 x64 и в PowerShell из папки проекта выполните:

```powershell
python -m venv .venv
.\.venv\Scripts\python.exe -m pip install -r requirements.txt
.\build.ps1
```

Для сборки переносимого ZIP выполните `.\package-win.ps1`. Скрипт скачивает официальный встраиваемый Python, проверяет его SHA‑256 и устанавливает бинарные зависимости из PyPI в папку сборки. Можно передать `-Python` с путём к установленному Python 3.14 x64.

Чтобы собрать EXE-установщик, установите [Inno Setup](https://jrsoftware.org/inno-setup/downloads) и выполните `.\build-installer.ps1 -Compiler "путь\к\ISCC.exe"` после сборки ZIP. Скрипт возьмёт файлы из `dist\portable` и создаст `dist\Govori-Setup.exe`.

ГОВОРИ! распространяется по [лицензии MIT](LICENSE). У Python, сторонних библиотек и моделей свои лицензии.
