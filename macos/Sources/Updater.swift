import Foundation

struct GitHubRelease: Decodable {
    struct Asset: Decodable {
        var name:String
        var browser_download_url:String
        var digest:String?
        var size:Int64
    }
    var tag_name:String
    var html_url:String
    var draft:Bool
    var prerelease:Bool
    var assets:[Asset]
    var package:Asset? {assets.first{$0.name=="Govori-macOS-arm64.pkg"}}
}
enum Updater {
    static var currentVersion:String {Bundle.main.object(forInfoDictionaryKey:"CFBundleShortVersionString") as? String ?? "0.0.0"}
    static func version(_ value:String)->[Int]? {
        let normalized=value.hasPrefix("macos-") ? String(value.dropFirst(6)) : value
        let text=normalized.hasPrefix("v") ? String(normalized.dropFirst()) : normalized
        let parts=text.split(separator:".",omittingEmptySubsequences:false)
        guard (2...4).contains(parts.count) else{return nil}
        var result:[Int]=[]
        for part in parts {guard !part.isEmpty,part.allSatisfy({$0.isNumber}),let number=Int(part) else{return nil};result.append(number)}
        return result+Array(repeating:0,count:4-result.count)
    }
    static func newer(_ release:GitHubRelease,than current:String)->Bool {
        guard !release.draft,!release.prerelease,let package=release.package,package.size>0,
              let remote=version(release.tag_name),let installed=version(current),
              let url=URL(string:package.browser_download_url),url.scheme=="https",url.host=="github.com",
              url.path.hasPrefix("/DiabloEN/speak/releases/download/") else{return false}
        return installed.lexicographicallyPrecedes(remote)
    }
    static func newest(_ releases:[GitHubRelease],than current:String)->GitHubRelease? {
        releases.filter{newer($0,than:current)}.max{version($0.tag_name)!.lexicographicallyPrecedes(version($1.tag_name)!)}
    }
    static func check(session:URLSession = .shared) async throws -> GitHubRelease? {
        var request=URLRequest(url:URL(string:"https://api.github.com/repos/DiabloEN/speak/releases?per_page=100")!)
        request.setValue("Govori-macOS/\(currentVersion)",forHTTPHeaderField:"User-Agent")
        request.setValue("application/vnd.github+json",forHTTPHeaderField:"Accept");request.timeoutInterval=20
        let (data,response)=try await session.data(for:request)
        guard let response=response as? HTTPURLResponse else{return nil}
        if response.statusCode==404{return nil}
        guard response.statusCode==200 else{throw failure("GitHub: HTTP \(response.statusCode)","GitHub: HTTP \(response.statusCode)")}
        let releases=try JSONDecoder().decode([GitHubRelease].self,from:data)
        return newest(releases,than:currentVersion)
    }
    static func download(_ release:GitHubRelease,progress:@escaping @Sendable(Double)->Void) async throws -> URL {
        guard version(release.tag_name) != nil,let asset=release.package,let digest=asset.digest,digest.hasPrefix("sha256:"),digest.count==71,
              let url=URL(string:asset.browser_download_url),url.scheme=="https",url.host=="github.com",url.path.hasPrefix("/DiabloEN/speak/releases/download/") else {
            throw failure("У обновления нет проверяемой контрольной суммы GitHub.","This update has no verifiable GitHub checksum.")
        }
        let directory=try Store.directory("updates")
        let partial=directory.appendingPathComponent(UUID().uuidString+".download")
        defer{try? FileManager.default.removeItem(at:partial)}
        _=try await ModelDownload(destination:partial,progress:progress).run(url)
        try Task.checkCancellation()
        let size=(try partial.resourceValues(forKeys:[.fileSizeKey])).fileSize ?? 0
        guard size==asset.size,try LocalWhisper.digest(partial)==String(digest.dropFirst(7)) else {
            throw failure("Обновление повреждено: контрольная сумма не совпала.","Update checksum verification failed.")
        }
        let final=directory.appendingPathComponent("Govori-\(release.tag_name)-macOS-arm64.pkg")
        if FileManager.default.fileExists(atPath:final.path){try FileManager.default.removeItem(at:final)}
        try FileManager.default.moveItem(at:partial,to:final)
        return final
    }
}
