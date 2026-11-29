import Foundation
import AppKit
import AVFoundation
import WebKit

// Exercise production services against synthetic audio and an in-process HTTP transport.
final class MockOpenAI: URLProtocol, @unchecked Sendable {
    static var hangs=false
    static var code = 200
    static var body = Data("{\"text\":\"Hello from the test\"}".utf8)
    override class func canInit(with request:URLRequest)->Bool { true }
    override class func canonicalRequest(for request:URLRequest)->URLRequest { request }
    override func startLoading() {
        if Self.hangs {return}
        let response=HTTPURLResponse(url:request.url!,statusCode:Self.code,httpVersion:nil,headerFields:["Content-Type":"application/json"])!
        client?.urlProtocol(self,didReceive:response,cacheStoragePolicy:.notAllowed);client?.urlProtocol(self,didLoad:Self.body);client?.urlProtocolDidFinishLoading(self)
    }
    override func stopLoading() {}
}
@MainActor enum SelfTests {
    static func require(_ value:Bool,_ label:String) throws { if !value { throw failure(label,label) }; print("PASS: \(label)") }
    static func run() async {
        do {
            let temp=FileManager.default.temporaryDirectory.appendingPathComponent("Govori-tests-"+UUID().uuidString)
            try FileManager.default.createDirectory(at:temp,withIntermediateDirectories:true);defer{try? FileManager.default.removeItem(at:temp)}
            let credential=CredentialFile(directory:temp.appendingPathComponent("credentials"))
            try credential.save("test-placeholder")
            try require(credential.read()=="test-placeholder","Credential survives reload without Keychain access")
            try require((try FileManager.default.attributesOfItem(atPath:credential.file.path)[.posixPermissions] as? Int)==0o600,"Credential file permissions are 0600")
            try require((try FileManager.default.attributesOfItem(atPath:credential.directory.path)[.posixPermissions] as? Int)==0o700,"Credential directory permissions are 0700")
            try credential.save("replacement-placeholder");try require(credential.read()=="replacement-placeholder","Credential is atomically replaced")
            try credential.save("");try require(credential.read()=="","Removing a credential clears its value")
            try UpdateTests.run(in:temp)
            let source=temp.appendingPathComponent("test.wav")
            var pcm=Data()
            for n in 0..<48_000 { var sample=Int16(sin(Double(n)*2 * .pi * 440/16_000)*4000).littleEndian; withUnsafeBytes(of:&sample){pcm.append(contentsOf:$0)} }
            var wav=AudioConverter.wavHeader(bytes:UInt32(pcm.count));wav.append(pcm);try wav.write(to:source)
            let board=NSPasteboard(name:NSPasteboard.Name("Govori-test-"+UUID().uuidString)),item=NSPasteboardItem()
            item.setString(source.absoluteString,forType:.fileURL);board.writeObjects([item])
            try require(FileDropTarget.files(board)==[source],"Native file pasteboard resolves the dragged local URL")
            board.releaseGlobally()
            let parts=try await AudioConverter.convert(source,into:temp,chunkSeconds:1)
            try require(parts.count==3,"PCM conversion splits 3 seconds into three exact chunks")
            for part in parts { try require((try Data(contentsOf:part)).count==32044,"WAV header and sample count") }
            let media=temp.appendingPathComponent("codec-test.mkv")
            try await FFmpeg.run(["-i",source.path,"-c:a","pcm_s16le",media.path],directory:temp)
            let decoded=try await AudioConverter.convert(media,into:temp,chunkSeconds:1)
            var samples=0.0
            for file in decoded {samples += try await AVURLAsset(url:file).load(.duration).seconds}
            try require(abs(samples-3)<0.01,"MKV audio is decoded through bundled FFmpeg without losing samples")
            let playback=try await FFmpeg.playback(media,into:temp)
            try require(try await AVURLAsset(url:playback).load(.isPlayable),"Unsupported media becomes playable CAF audio")
            let body=temp.appendingPathComponent("request.multipart")
            try Cloud.multipart(file:parts[0],model:"gpt-transcribe",language:"ru",boundary:"BOUNDARY",to:body)
            let multipart=try Data(contentsOf:body)
            try require(multipart.range(of:Data("name=\"languages[]\"\r\n\r\nru".utf8)) != nil,"Current transcription language field")
            try require(multipart.suffix(14)==Data("--BOUNDARY--\r\n".utf8).suffix(14),"Multipart boundary terminates")
            let configuration=URLSessionConfiguration.ephemeral;configuration.protocolClasses=[MockOpenAI.self];let session=URLSession(configuration:configuration)
            let text=try await Cloud.transcribe(file:parts[0],key:"test-placeholder",model:"gpt-transcribe",language:"auto",session:session)
            try require(text=="Hello from the test","OpenAI JSON response handling (mock transport)")
            MockOpenAI.code=401;MockOpenAI.body=Data("{\"error\":{\"message\":\"Invalid API key\"}}".utf8)
            do { _=try await Cloud.transcribe(file:parts[0],key:"test-placeholder",model:"gpt-transcribe",language:"auto",session:session);throw failure("401 accepted","401 accepted") }
            catch let error as AppFailure { try require(error.en.contains("Invalid API key"),"OpenAI authentication errors are surfaced") }
            MockOpenAI.hangs=true
            let pending=Task {try await Cloud.transcribe(file:parts[0],key:"test-placeholder",model:"gpt-transcribe",language:"auto",session:session)}
            try await Task.sleep(nanoseconds:50_000_000);pending.cancel()
            do {_=try await pending.value;throw failure("Cancellation ignored","Cancellation ignored")}
            catch is CancellationError {try require(true,"Cancelling a stalled OpenAI upload returns cancellation")}
            MockOpenAI.hangs=false
            session.invalidateAndCancel()
            let entry=Entry(path:source.path,name:"Тест",text:"Привет, мир!",engine:"test")
            let restored=try JSONDecoder().decode([Entry].self,from:JSONEncoder().encode([entry]))
            try require(restored.first?.text==entry.text,"RU/EN library persistence encoding")
            if let i=CommandLine.arguments.firstIndex(of:"--whisper-model"),CommandLine.arguments.count>i+1 {
                let model=URL(fileURLWithPath:CommandLine.arguments[i+1])
                let sample=Bundle.main.resourceURL!.appendingPathComponent("test-speech.wav")
                let (text,log)=try await LocalWhisper.transcribe(file:sample,model:model,language:"en")
                try require(text.lowercased().contains("country"),"Real Whisper speech transcription")
                try require(log.contains("using Metal backend") || log.contains("Metal total size") || log.contains("ggml_metal_init"),"Real Metal backend initialized")
                print("WHISPER: \(text)")
                print(log.split(separator:"\n").filter{$0.contains("Metal") || $0.contains("GPU")}.joined(separator:"\n"))
            }
            let versions=[Transcript(text:"Cloud text",engine:"OpenAI"),Transcript(text:"Local text",engine:"Metal")]
            var libraryEntry=entry;libraryEntry.transcripts=versions
            var imported=[libraryEntry]
            try require(LibraryImport.extensions.contains(media.pathExtension),"MKV is accepted by the file importer")
            try require(LibraryImport.moveToTop(media,in:&imported) && imported[0].path==media.path,"New media appears at the top")
            try require(!LibraryImport.moveToTop(source,in:&imported) && imported[0].id==libraryEntry.id && imported[0].versions.count==2 && imported.count==2,"Repeated import moves the original row up and keeps all transcripts")
            let library=try JSONDecoder().decode(Entry.self,from:JSONEncoder().encode(libraryEntry))
            try require(library.versions.map(\.text)==["Cloud text","Local text"],"Multiple transcript versions survive persistence")
            let asset=GitHubRelease.Asset(name:"Govori-macOS-arm64.zip",browser_download_url:"https://github.com/DiabloEN/speak/releases/download/v1.7.0/Govori-macOS-arm64.zip",digest:nil,size:100)
            var release=GitHubRelease(tag_name:"v1.7.0",html_url:"https://github.com/DiabloEN/speak/releases/tag/v1.7.0",draft:false,prerelease:false,assets:[asset])
            try require(Updater.newer(release,than:"1.6.10"),"Updater detects newer macOS release")
            try require(!Updater.newer(release,than:"1.10.0"),"Updater compares numeric versions correctly")
            var windows=release;windows.tag_name="v9.0.0";windows.assets=[]
            try require(Updater.newest([windows,release],than:"1.6.10")?.tag_name=="v1.7.0","Newer Windows-only release does not hide macOS updates")
            try require(Updater.version("macos-v1.6.10.1")==[1,6,10,1],"macOS release tags use an independent build version")
            release.prerelease=true;try require(!Updater.newer(release,than:"1.0.0"),"Updater ignores prereleases")
            release.prerelease=false;release.assets=[];try require(!Updater.newer(release,than:"1.0.0"),"Updater ignores Windows-only releases")
            if let i=CommandLine.arguments.firstIndex(of:"--ui-output"),CommandLine.arguments.count>i+1 {try await UITests.run(output:URL(fileURLWithPath:CommandLine.arguments[i+1]))}
            if CommandLine.arguments.contains("--cloud-test") {
                guard let key=APIKeyStore.read(),!key.isEmpty else {throw failure("API key missing","API key missing")}
                let dir=temp.appendingPathComponent("cloud");try FileManager.default.createDirectory(at:dir,withIntermediateDirectories:true)
                let source=Bundle.main.resourceURL!.appendingPathComponent("test-speech.wav")
                let parts=try await AudioConverter.convert(source,into:dir)
                let text=try await Cloud.transcribe(file:parts[0],key:key,model:"gpt-transcribe",language:"en")
                try require(text.lowercased().contains("country"),"Real OpenAI transcription with saved API key")
            }
            print("SELF-TEST PASSED")
        } catch { print("SELF-TEST FAILED: \(error)"); exit(1) }
    }
}
