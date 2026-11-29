import Foundation
import Darwin

struct UpdateFailure:LocalizedError {
    let message:String
    var errorDescription:String? {message}
}
struct UpdatePlan:Codable {
    var target:String
    var directory:String
    var version:String
    var hostPID:Int32
    var token:String
    var language:String
    var root:URL {URL(fileURLWithPath:directory,isDirectory:true)}
    var application:URL {URL(fileURLWithPath:target,isDirectory:true)}
    var staged:URL {root.appendingPathComponent("Govori.app",isDirectory:true)}
    var ready:URL {root.appendingPathComponent("ready")}
    var launched:URL {root.appendingPathComponent("launched")}
    func validatePaths() throws {
        let parent=application.deletingLastPathComponent().standardizedFileURL
        guard application.pathExtension=="app",root.deletingLastPathComponent().standardizedFileURL==parent,
              root.lastPathComponent==".Govori-update-"+token,UUID(uuidString:token) != nil,
              application.resolvingSymlinksInPath()==application.standardizedFileURL,
              root.resolvingSymlinksInPath()==root.standardizedFileURL,
              (try root.resourceValues(forKeys:[.isDirectoryKey])).isDirectory==true,
              (try FileManager.default.attributesOfItem(atPath:root.path)[.ownerAccountID] as? NSNumber)?.uint32Value==getuid()
        else {throw UpdateFailure(message:"Invalid update location")}
    }
}
enum UpdateTransaction {
    static let bundleID="com.diabloen.govori"
    static func run(_ executable:String,_ arguments:[String]) throws {
        let process=Process();process.executableURL=URL(fileURLWithPath:executable);process.arguments=arguments
        process.standardInput=FileHandle.nullDevice;process.standardOutput=FileHandle.nullDevice;process.standardError=FileHandle.nullDevice
        try process.run();process.waitUntilExit()
        guard process.terminationStatus==0 else{throw UpdateFailure(message:"Update validation failed: "+URL(fileURLWithPath:executable).lastPathComponent)}
    }
    static func validateBundle(_ url:URL,version:String?=nil) throws {
        let fm=FileManager.default
        guard let info=NSDictionary(contentsOf:url.appendingPathComponent("Contents/Info.plist")),
              info["CFBundleIdentifier"] as? String==bundleID,
              info["CFBundleExecutable"] as? String=="Govori",
              version==nil || info["CFBundleShortVersionString"] as? String==version,
              fm.isExecutableFile(atPath:url.appendingPathComponent("Contents/MacOS/Govori").path)
        else{throw UpdateFailure(message:"Unexpected application identity or version")}
        guard let files=fm.enumerator(at:url,includingPropertiesForKeys:[.isSymbolicLinkKey,.isRegularFileKey,.isDirectoryKey]) else{throw UpdateFailure(message:"Cannot inspect update")}
        for case let file as URL in files {
            let v=try file.resourceValues(forKeys:[.isSymbolicLinkKey,.isRegularFileKey,.isDirectoryKey])
            guard v.isSymbolicLink != true,v.isRegularFile==true || v.isDirectory==true else{throw UpdateFailure(message:"Unexpected file type in update")}
        }
        try run("/usr/bin/codesign",["--verify","--deep","--strict",url.path])
        try run("/usr/bin/lipo",[url.appendingPathComponent("Contents/MacOS/Govori").path,"-verify_arch","arm64"])
    }
    // Inspect the central directory before handing an archive to the system extractor.
    // Our app has no symlinks/framework links; accepting them is unnecessary.
    static func validateArchive(_ url:URL) throws {
        let data=try Data(contentsOf:url,options:.mappedIfSafe)
        func fail() -> UpdateFailure {UpdateFailure(message:"Invalid or unsafe update archive")}
        func n(_ offset:Int,_ size:Int)throws->Int {
            guard offset>=0,offset+size<=data.count else{throw fail()}
            return (0..<size).reduce(0){$0 | Int(data[offset+$1]) << (8*$1)}
        }
        guard data.count>=22,data.count<=512*1024*1024 else{throw fail()}
        var end:Int?
        for offset in stride(from:data.count-22,through:max(0,data.count-65557),by:-1) {
            if try n(offset,4)==0x06054b50 {end=offset;break}
        }
        guard let end,try n(end+4,2)==0,try n(end+6,2)==0,try n(end+8,2)==n(end+10,2),
              try end+22+n(end+20,2)==data.count else{throw fail()}
        let count=try n(end+10,2),start=try n(end+16,4),size=try n(end+12,4)
        guard count>0,count<20000,start+size==end else{throw fail()}
        var position=start,total=0,seen=Set<String>()
        for _ in 0..<count {
            guard try n(position,4)==0x02014b50,try n(position+8,2)&1==0 else{throw fail()}
            let method=try n(position+10,2),length=try n(position+28,2),extra=try n(position+30,2),comment=try n(position+32,2)
            let mode=(try n(position+38,4))>>16,kind=mode&0xf000
            let nameStart=position+46,next=nameStart+length+extra+comment
            guard next<=end,length>0,[0,8].contains(method),[0,0x8000,0x4000].contains(kind),
                  let name=String(data:data[nameStart..<(nameStart+length)],encoding:.utf8),
                  name.hasPrefix("Govori.app/"),!name.contains("\\"),!name.contains(":"),
                  name.unicodeScalars.allSatisfy({$0.value>=32 && $0.value<127}),
                  !name.split(separator:"/",omittingEmptySubsequences:false).contains(where:{$0==".." || $0=="."}),
                  seen.insert(name.lowercased()).inserted else{throw fail()}
            let local=try n(position+42,4),compressed=try n(position+20,4)
            guard local<start,try n(local,4)==0x04034b50,try n(local+6,2)==n(position+8,2),try n(local+8,2)==method,
                  try n(local+26,2)==length else{throw fail()}
            let localName=local+30,localExtra=try n(local+28,2)
            guard localName+length+localExtra+compressed<=start,
                  data[localName..<(localName+length)]==data[nameStart..<(nameStart+length)] else{throw fail()}
            total += try n(position+24,4)
            guard total<=1024*1024*1024 else{throw fail()}
            position=next
        }
        guard position==end else{throw fail()}
    }
    static func prepare(archive:URL,target:URL,version:String,hostPID:Int32,language:String) throws -> UpdatePlan {
        let fm=FileManager.default,parent=target.deletingLastPathComponent()
        guard fm.isWritableFile(atPath:parent.path),fm.isWritableFile(atPath:target.path) else {
            throw UpdateFailure(message:"Move Govori to your user Applications folder before updating")
        }
        try validateBundle(target)
        try validateArchive(archive)
        let free=(try fm.attributesOfFileSystem(forPath:parent.path)[.systemFreeSize] as? NSNumber)?.int64Value ?? 0
        guard free>2*1024*1024*1024 else{throw UpdateFailure(message:"At least 2 GB of free space is required to update safely")}
        let token=UUID().uuidString,root=parent.appendingPathComponent(".Govori-update-"+token,isDirectory:true)
        try fm.createDirectory(at:root,withIntermediateDirectories:false,attributes:[.posixPermissions:0o700])
        do {
            let plan=UpdatePlan(target:target.path,directory:root.path,version:version,hostPID:hostPID,token:token,language:language)
            try plan.validatePaths()
            try run("/usr/bin/ditto",["-x","-k",archive.path,root.path])
            try validateBundle(plan.staged,version:version)
            try JSONEncoder().encode(plan).write(to:root.appendingPathComponent("plan.json"),options:.atomic)
            return plan
        }catch{try? fm.removeItem(at:root);throw error}
    }
    // Both directories are on the same volume. RENAME_SWAP is a single atomic operation:
    // a failed operation never removes the installed app, and swapping again rolls back.
    static func swap(_ plan:UpdatePlan) throws {
        try plan.validatePaths()
        guard renameatx_np(AT_FDCWD,plan.staged.path,AT_FDCWD,plan.application.path,UInt32(RENAME_SWAP))==0 else {
            throw POSIXError(POSIXErrorCode(rawValue:errno) ?? .EIO)
        }
    }
    static func acknowledge(planURL:URL,currentBundle:URL) throws {
        let plan=try JSONDecoder().decode(UpdatePlan.self,from:Data(contentsOf:planURL))
        try plan.validatePaths()
        guard plan.application.standardizedFileURL==currentBundle.standardizedFileURL,
              planURL.standardizedFileURL==plan.root.appendingPathComponent("plan.json").standardizedFileURL,
              Bundle.main.object(forInfoDictionaryKey:"CFBundleShortVersionString") as? String==plan.version else{return}
        try Data(plan.token.utf8).write(to:plan.launched,options:.atomic)
    }
}
