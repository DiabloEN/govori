import AppKit
import AVFoundation
import CryptoKit

struct AppFailure: LocalizedError {
    let ru: String
    let en: String
    var errorDescription: String? { en }
}
func failure(_ ru: String, _ en: String) -> AppFailure { AppFailure(ru: ru, en: en) }

struct Transcript: Codable, Identifiable {
    var id=UUID().uuidString
    var text:String
    var engine:String
}
struct Entry: Codable, Identifiable {
    var id = UUID().uuidString
    var path: String
    var name: String
    var text = ""
    var engine = ""
    var created = Date()
    var owned = false
    var audioRemoved:Bool? = nil
    var transcripts:[Transcript]? = nil
    var versions:[Transcript] { transcripts ?? (engine.isEmpty ? [] : [Transcript(id:id+"-legacy",text:text,engine:engine)]) }
}

enum LibraryImport {
    static let extensions:Set<String>=["wav","mp3","m4a","mp4","mov","aiff","aif","caf","flac","aac","mkv","mka","webm","ogg","opus","wma","wmv","avi","mpeg","mpg","ts","ac3","eac3","amr","ape"]
    // Returns true for a new row; an existing row retains all transcript versions.
    static func moveToTop(_ url:URL,in entries:inout [Entry])->Bool {
        if let index=entries.firstIndex(where:{URL(fileURLWithPath:$0.path).standardizedFileURL==url.standardizedFileURL}) {
            var entry=entries.remove(at:index);entry.audioRemoved=false;entries.insert(entry,at:0);return false
        }
        entries.insert(Entry(path:url.path,name:url.lastPathComponent),at:0);return true
    }
}

enum Store {
    static let root: URL = {
        if let override = ProcessInfo.processInfo.environment["GOVORI_DATA_DIR"] { return URL(fileURLWithPath: override) }
        return FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0].appendingPathComponent("Govori", isDirectory: true)
    }()
    static func directory(_ name: String) throws -> URL {
        let url = root.appendingPathComponent(name, isDirectory: true)
        try FileManager.default.createDirectory(at: url, withIntermediateDirectories: true)
        return url
    }
    static func save(_ entries: [Entry]) throws {
        _ = try directory("")
        try JSONEncoder().encode(entries).write(to: root.appendingPathComponent("library.json"), options: .atomic)
    }
    static func load() throws -> [Entry] {
        let file = root.appendingPathComponent("library.json")
        guard FileManager.default.fileExists(atPath: file.path) else { return [] }
        do { return try JSONDecoder().decode([Entry].self, from: Data(contentsOf: file)) }
        catch {
            // Preserve unreadable history before a later save can replace library.json.
            try FileManager.default.copyItem(at: file, to: root.appendingPathComponent("library-recovery-" + UUID().uuidString + ".json"))
            throw error
        }
    }
}

// App-specific storage deliberately avoids Keychain authorization prompts, including after updates.
// The private directory and credential file are accessible only by the current macOS user.
struct CredentialFile {
    let directory: URL
    var file: URL { directory.appendingPathComponent("openai-key") }
    func read() -> String? { guard let data=try? Data(contentsOf:file) else{return nil};return String(data:data,encoding:.utf8) }
    func save(_ value:String) throws {
        let fm=FileManager.default
        try fm.createDirectory(at:directory,withIntermediateDirectories:true,attributes:[.posixPermissions:0o700])
        try fm.setAttributes([.posixPermissions:0o700],ofItemAtPath:directory.path)
        let temporary=directory.appendingPathComponent(UUID().uuidString)
        defer {try? fm.removeItem(at:temporary)}
        guard fm.createFile(atPath:temporary.path,contents:Data(value.utf8),attributes:[.posixPermissions:0o600]) else {
            throw failure("Не удалось сохранить API-ключ.","Could not save the API key.")
        }
        guard rename(temporary.path,file.path)==0 else {throw POSIXError(POSIXErrorCode(rawValue:errno) ?? .EIO)}
    }
}
enum APIKeyStore {
    static let storage=CredentialFile(directory:Store.root.appendingPathComponent("credentials",isDirectory:true))
    static func read() -> String? {
        guard let value=storage.read(),!value.isEmpty else{return nil}
        return value
    }
    static func save(_ value:String) throws {try storage.save(value)}
    static func remove() throws {try storage.save("")}
}

// Decode using macOS codecs, stream PCM to disk, and bound cloud chunks to 10 minutes (19.2 MB).
// Never load an entire recording or video into RAM.
enum AudioConverter {
    static let sampleRate = 16_000
    static func wavHeader(bytes: UInt32) -> Data {
        var data = Data()
        func ascii(_ s: String) { data.append(Data(s.utf8)) }
        func u32(_ v: UInt32) { var n = v.littleEndian; withUnsafeBytes(of: &n) { data.append(contentsOf: $0) } }
        func u16(_ v: UInt16) { var n = v.littleEndian; withUnsafeBytes(of: &n) { data.append(contentsOf: $0) } }
        ascii("RIFF"); u32(bytes + 36); ascii("WAVEfmt "); u32(16); u16(1); u16(1)
        u32(16_000); u32(32_000); u16(2); u16(16); ascii("data"); u32(bytes)
        return data
    }
    static func convert(_ url: URL, into directory: URL, chunkSeconds: Int = 600) async throws -> [URL] {
        do { return try await convertNative(url, into: directory, chunkSeconds: chunkSeconds) }
        catch {
            try Task.checkCancellation()
            return try await FFmpeg.convert(url, into: directory, chunkSeconds: chunkSeconds)
        }
    }
    static func convertNative(_ url: URL, into directory: URL, chunkSeconds: Int = 600) async throws -> [URL] {
        let asset = AVURLAsset(url: url)
        guard let track = try await asset.loadTracks(withMediaType: .audio).first else {
            throw failure("В файле нет аудиодорожки.", "This file has no audio track.")
        }
        let reader = try AVAssetReader(asset: asset)
        let settings: [String: Any] = [AVFormatIDKey: kAudioFormatLinearPCM, AVSampleRateKey: 16000,
            AVNumberOfChannelsKey: 1, AVLinearPCMBitDepthKey: 16, AVLinearPCMIsFloatKey: false,
            AVLinearPCMIsBigEndianKey: false, AVLinearPCMIsNonInterleaved: false]
        let output = AVAssetReaderTrackOutput(track: track, outputSettings: settings)
        output.alwaysCopiesSampleData = false
        guard reader.canAdd(output) else { throw failure("Этот формат не поддерживается macOS.", "macOS cannot decode this format.") }
        reader.add(output)
        guard reader.startReading() else { throw reader.error ?? failure("Не удалось открыть аудио.", "Could not open audio.") }
        let limit = min(chunkSeconds * 32_000, Int(UInt32.max) - 36)
        var files: [URL] = []; var handle: FileHandle?; var written = 0
        func finish() throws {
            if let current = handle {
                try current.seek(toOffset: 0); try current.write(contentsOf: wavHeader(bytes: UInt32(written)))
                try current.close(); handle = nil
            }
        }
        defer { try? handle?.close(); reader.cancelReading() }
        while let buffer = output.copyNextSampleBuffer() {
            try Task.checkCancellation()
            guard let block = CMSampleBufferGetDataBuffer(buffer) else { continue }
            let count = CMBlockBufferGetDataLength(block)
            var data = Data(count: count)
            let status = data.withUnsafeMutableBytes { CMBlockBufferCopyDataBytes(block, atOffset: 0, dataLength: count, destination: $0.baseAddress!) }
            guard status == noErr else { throw failure("Ошибка декодирования аудио.", "Audio decoding failed.") }
            var offset = 0
            while offset < data.count {
                if handle == nil {
                    let file = directory.appendingPathComponent("part-\(files.count).wav")
                    try wavHeader(bytes: 0).write(to: file)
                    handle = try FileHandle(forWritingTo: file); try handle!.seekToEnd()
                    files.append(file); written = 0
                }
                let size = min(limit - written, data.count - offset)
                try handle!.write(contentsOf: data[offset..<(offset + size)])
                written += size; offset += size
                if written == limit { try finish() }
            }
        }
        try finish()
        guard reader.status == .completed else { throw reader.error ?? failure("Аудио повреждено.", "Audio decoding did not complete.") }
        guard !files.isEmpty else { throw failure("Файл не содержит звука.", "The file contains no audio.") }
        return files
    }
}

final class UploadProgress:NSObject,URLSessionTaskDelegate,@unchecked Sendable {
    let report:@Sendable(Double)->Void
    init(_ report:@escaping @Sendable(Double)->Void){self.report=report}
    func urlSession(_ session:URLSession,task:URLSessionTask,didSendBodyData bytesSent:Int64,totalBytesSent:Int64,totalBytesExpectedToSend:Int64) {
        if totalBytesExpectedToSend>0 {report(min(1,Double(totalBytesSent)/Double(totalBytesExpectedToSend)))}
    }
}
enum Cloud {
    static let session:URLSession = {
        let config=URLSessionConfiguration.ephemeral
        config.timeoutIntervalForRequest=90
        config.timeoutIntervalForResource=300
        config.waitsForConnectivity=false
        return URLSession(configuration:config)
    }()
    static func models(key:String) async throws -> [String] {
        var request=URLRequest(url:URL(string:"https://api.openai.com/v1/models")!);request.setValue("Bearer \(key)",forHTTPHeaderField:"Authorization");request.timeoutInterval=20
        let(data,response)=try await session.data(for:request)
        guard (response as? HTTPURLResponse)?.statusCode==200 else{throw failure("Не удалось загрузить список моделей OpenAI.","Could not load OpenAI models.")}
        struct Response:Decodable{struct Model:Decodable{var id:String};var data:[Model]}
        let available=try JSONDecoder().decode(Response.self,from:data).data.map(\.id)
        let preferred=["gpt-transcribe","gpt-4o-mini-transcribe","gpt-4o-transcribe","whisper-1"]
        return preferred.filter{available.contains($0)}+available.filter{$0.hasPrefix("gpt-4o-mini-transcribe-")}.sorted()
    }
    static let endpoint = URL(string: "https://api.openai.com/v1/audio/transcriptions")!
    static func multipart(file: URL, model: String, language: String, boundary: String, to target: URL) throws {
        FileManager.default.createFile(atPath: target.path, contents: nil)
        let out = try FileHandle(forWritingTo: target); defer { try? out.close() }
        func write(_ s: String) throws { try out.write(contentsOf: Data(s.utf8)) }
        func field(_ key: String, _ value: String) throws { try write("--\(boundary)\r\nContent-Disposition: form-data; name=\"\(key)\"\r\n\r\n\(value)\r\n") }
        try field("model", model)
        if language != "auto" { try field(model == "gpt-transcribe" ? "languages[]" : "language", language) }
        try write("--\(boundary)\r\nContent-Disposition: form-data; name=\"file\"; filename=\"audio.wav\"\r\nContent-Type: audio/wav\r\n\r\n")
        let input = try FileHandle(forReadingFrom: file); defer { try? input.close() }
        while let chunk = try input.read(upToCount: 64 * 1024), !chunk.isEmpty { try out.write(contentsOf: chunk) }
        try write("\r\n--\(boundary)--\r\n")
    }
    static func transcribe(file: URL, key: String, model: String, language: String, session: URLSession = Cloud.session, progress:@escaping @Sendable(Double)->Void = {_ in}) async throws -> String {
        let boundary = "Govori-" + UUID().uuidString
        let body = file.deletingLastPathComponent().appendingPathComponent(UUID().uuidString + ".multipart")
        defer { try? FileManager.default.removeItem(at: body) }
        try multipart(file: file, model: model, language: language, boundary: boundary, to: body)
        var request = URLRequest(url: endpoint); request.httpMethod = "POST"; request.timeoutInterval = 90
        request.setValue("Bearer \(key)", forHTTPHeaderField: "Authorization")
        request.setValue("multipart/form-data; boundary=\(boundary)", forHTTPHeaderField: "Content-Type")
        let data:Data, response:URLResponse
        do {(data,response)=try await session.upload(for:request,fromFile:body,delegate:UploadProgress(progress))}
        catch {
            if Task.isCancelled {throw CancellationError()}
            if (error as? URLError)?.code == .timedOut {
                throw failure("OpenAI не ответил вовремя. Проверьте соединение и повторите распознавание. Запись сохранена.","OpenAI did not respond in time. Check your connection and retry. Your recording is saved.")
            }
            throw error
        }
        try Task.checkCancellation()
        guard let http = response as? HTTPURLResponse else { throw failure("Нет ответа OpenAI.", "No response from OpenAI.") }
        guard (200..<300).contains(http.statusCode) else {
            struct APIError: Decodable { struct Detail: Decodable { var message: String }; var error: Detail }
            let detail = (try? JSONDecoder().decode(APIError.self, from: data).error.message) ?? "HTTP \(http.statusCode)"
            // Never include request headers, credentials, or audio in errors/logs.
            throw failure("OpenAI: \(detail)", "OpenAI: \(detail)")
        }
        struct Response: Decodable { let text: String }
        return try JSONDecoder().decode(Response.self, from: data).text.trimmingCharacters(in: .whitespacesAndNewlines)
    }
}

// URLSession's download task keeps model downloads off the main thread and out of RAM.
final class ModelDownload: NSObject, URLSessionDownloadDelegate, @unchecked Sendable {
    private var continuation: CheckedContinuation<URL, Error>?
    private var session: URLSession?
    private let destination: URL
    private let timeout:TimeInterval
    private let progress: @Sendable (Double) -> Void
    init(destination: URL, timeout:TimeInterval=7200, progress: @escaping @Sendable (Double) -> Void) { self.destination = destination; self.timeout=timeout; self.progress = progress }
    func run(_ url: URL) async throws -> URL {
        try await withTaskCancellationHandler(operation: {
            try await withCheckedThrowingContinuation { continuation in
                self.continuation = continuation
                let config = URLSessionConfiguration.ephemeral; config.timeoutIntervalForResource = timeout
                let session = URLSession(configuration: config, delegate: self, delegateQueue: nil)
                self.session = session
                session.downloadTask(with: url).resume()
                if Task.isCancelled { session.invalidateAndCancel() }
            }
        }, onCancel: { self.session?.invalidateAndCancel() })
    }
    func urlSession(_ session: URLSession, downloadTask: URLSessionDownloadTask, didWriteData: Int64, totalBytesWritten: Int64, totalBytesExpectedToWrite: Int64) {
        if totalBytesExpectedToWrite > 0 { progress(Double(totalBytesWritten) / Double(totalBytesExpectedToWrite)) }
    }
    func urlSession(_ session: URLSession, downloadTask: URLSessionDownloadTask, didFinishDownloadingTo location: URL) {
        do {
            guard let response = downloadTask.response as? HTTPURLResponse, (200..<300).contains(response.statusCode) else {
                throw failure("Не удалось скачать файл.", "File download failed.")
            }
            try FileManager.default.moveItem(at: location, to: destination)
            continuation?.resume(returning: destination); continuation = nil
        } catch { continuation?.resume(throwing: error); continuation = nil }
    }
    func urlSession(_ session: URLSession, task: URLSessionTask, didCompleteWithError error: Error?) {
        if let error { continuation?.resume(throwing: error); continuation = nil }
        session.finishTasksAndInvalidate(); self.session = nil
    }
}

final class ProcessBox: @unchecked Sendable {
    private let lock = NSLock()
    private var process: Process?
    private var cancelled = false
    func launch(_ value: Process) throws {
        lock.lock(); defer { lock.unlock() }
        if cancelled { throw CancellationError() }
        process = value; try value.run()
    }
    func cancel() {
        lock.lock(); defer { lock.unlock() }
        cancelled = true
        if let process, process.isRunning { process.terminate() }
    }
}

enum LocalWhisper {
    struct Model:Codable {var name:String;var label:String;var file:String;var sha256:String;var bytes:Int64}
    static var models:[Model] {
        guard let url=Bundle.main.url(forResource:"whisper-models",withExtension:"json"),let data=try? Data(contentsOf:url) else{return []}
        return (try? JSONDecoder().decode([Model].self,from:data)) ?? []
    }
    static func digest(_ file: URL) throws -> String {
        let input = try FileHandle(forReadingFrom: file); defer { try? input.close() }
        var hash = SHA256()
        while let data = try input.read(upToCount: 1024 * 1024), !data.isEmpty { hash.update(data: data) }
        return hash.finalize().map { String(format: "%02x", $0) }.joined()
    }
    static func model(name:String="base",progress: @escaping @Sendable (Double) -> Void) async throws -> URL {
        guard let spec=models.first(where:{$0.name==name}) else{throw failure("Неизвестная модель Whisper.","Unknown Whisper model.")}
        let modelName=spec.file,modelSHA=spec.sha256
        let directory = try Store.directory("models")
        let file = directory.appendingPathComponent(modelName)
        if FileManager.default.fileExists(atPath: file.path) {
            guard modelSHA.count == 64, try digest(file) == modelSHA else {
                throw failure("Модель повреждена. Удалите \(modelName) из папки моделей и повторите загрузку.", "Model checksum failed. Remove \(modelName) from the models folder and download again.")
            }
            return file
        }
        let temp = directory.appendingPathComponent(UUID().uuidString + ".download")
        defer { try? FileManager.default.removeItem(at: temp) }
        _ = try await ModelDownload(destination: temp, progress: progress).run(URL(string: "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/\(modelName)")!)
        try Task.checkCancellation()
        guard modelSHA.count == 64, try digest(temp) == modelSHA else { throw failure("Контрольная сумма модели не совпала.", "Model checksum mismatch.") }
        try FileManager.default.moveItem(at: temp, to: file)
        return file
    }
    static func transcribe(file: URL, model: URL, language: String, executable: URL? = nil) async throws -> (String, String) {
        let binary = executable ?? Bundle.main.bundleURL.appendingPathComponent("Contents/Helpers/whisper-cli")
        let prefix = file.deletingLastPathComponent().appendingPathComponent(UUID().uuidString)
        let log = prefix.appendingPathExtension("log")
        FileManager.default.createFile(atPath: log.path, contents: nil)
        let output = try FileHandle(forWritingTo: log)
        let box = ProcessBox()
        defer { try? output.close(); try? FileManager.default.removeItem(at: log); try? FileManager.default.removeItem(at: prefix.appendingPathExtension("txt")) }
        let code: Int32 = try await withTaskCancellationHandler(operation: {
            try await withCheckedThrowingContinuation { continuation in
                let process = Process(); process.executableURL = binary
                process.arguments = ["-m", model.path, "-f", file.path, "-l", language, "-otxt", "-of", prefix.path, "-nt", "-t", "4"]
                process.standardOutput = output; process.standardError = output
                process.terminationHandler = { p in continuation.resume(returning: p.terminationStatus) }
                do { try box.launch(process) } catch { continuation.resume(throwing: error) }
            }
        }, onCancel: { box.cancel() })
        try Task.checkCancellation()
        let diagnostic = (try? String(contentsOf: log, encoding: .utf8)) ?? ""
        guard code == 0 else { throw failure("Whisper завершился с ошибкой \(code). \(diagnostic.suffix(1800))", "Whisper exited with code \(code). \(diagnostic.suffix(1800))") }
        let text = try String(contentsOf: prefix.appendingPathExtension("txt"), encoding: .utf8).trimmingCharacters(in: .whitespacesAndNewlines)
        return (text, diagnostic)
    }
}
