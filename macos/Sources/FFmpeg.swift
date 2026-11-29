import Foundation

// A separate LGPL executable supplies codecs absent from AVFoundation.
// Input is always a local file; the build has no network protocols.
enum FFmpeg {
    static let binary = Bundle.main.bundleURL.appendingPathComponent("Contents/Helpers/ffmpeg")
    static func run(_ arguments: [String], directory: URL) async throws {
        let log = directory.appendingPathComponent(UUID().uuidString + ".log")
        FileManager.default.createFile(atPath: log.path, contents: nil)
        let output = try FileHandle(forWritingTo: log)
        defer { try? output.close(); try? FileManager.default.removeItem(at: log) }
        let box = ProcessBox()
        let code: Int32 = try await withTaskCancellationHandler(operation: {
            try await withCheckedThrowingContinuation { continuation in
                let process = Process(); process.executableURL = binary
                process.arguments = ["-nostdin", "-v", "error", "-y"] + arguments
                process.standardInput = FileHandle.nullDevice
                process.standardOutput = output; process.standardError = output
                process.terminationHandler = { continuation.resume(returning: $0.terminationStatus) }
                do { try box.launch(process) } catch { continuation.resume(throwing: error) }
            }
        }, onCancel: { box.cancel() })
        try Task.checkCancellation()
        // Decoder logs can contain filenames; keep them temporary and show a neutral error.
        guard code == 0 else { throw failure("Не удалось прочитать аудиодорожку. Файл повреждён или кодек не поддерживается.", "Could not decode the audio track. The file may be damaged or use an unsupported codec.") }
    }
    static func convert(_ source: URL, into directory: URL, chunkSeconds: Int = 600) async throws -> [URL] {
        let prefix = "decoded-" + UUID().uuidString
        let pattern = directory.appendingPathComponent(prefix + "-%04d.wav")
        try await run(["-i", source.path, "-map", "0:a:0", "-vn", "-ac", "1", "-ar", "16000", "-c:a", "pcm_s16le", "-f", "segment", "-segment_time", String(chunkSeconds), "-reset_timestamps", "1", pattern.path], directory: directory)
        let files = try FileManager.default.contentsOfDirectory(at: directory, includingPropertiesForKeys: nil).filter { $0.lastPathComponent.hasPrefix(prefix) && $0.pathExtension == "wav" }.sorted { $0.path < $1.path }
        guard !files.isEmpty else { throw failure("В файле нет звука.", "The file contains no audio.") }
        return files
    }
    static func playback(_ source: URL, into directory: URL) async throws -> URL {
        let target = directory.appendingPathComponent("playback.caf")
        try await run(["-i", source.path, "-map", "0:a:0", "-vn", "-c:a", "pcm_s16le", target.path], directory: directory)
        return target
    }
}
