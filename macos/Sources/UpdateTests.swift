import Foundation

@MainActor enum UpdateTests {
    static func run(in temporary:URL) throws {
        try UpdateTransaction.validateBundle(Bundle.main.bundleURL)
        try SelfTests.require(true,"Installed update candidate has a valid arm64 bundle and code signature")
        let realArchive=temporary.appendingPathComponent("signed-app.zip")
        try UpdateTransaction.run("/usr/bin/ditto",["-c","-k","--norsrc","--keepParent",Bundle.main.bundleURL.path,realArchive.path])
        try UpdateTransaction.validateArchive(realArchive)
        try SelfTests.require(true,"Actual signed application ZIP passes archive validation")
        let fm=FileManager.default,token=UUID().uuidString
        let target=temporary.appendingPathComponent("Govori.app",isDirectory:true)
        let stage=temporary.appendingPathComponent(".Govori-update-"+token,isDirectory:true)
        let plan=UpdatePlan(target:target.path,directory:stage.path,version:"9.0.0",hostPID:123,token:token,language:"en")
        try fm.createDirectory(at:target,withIntermediateDirectories:true)
        try fm.createDirectory(at:plan.staged,withIntermediateDirectories:true)
        try Data("old".utf8).write(to:target.appendingPathComponent("marker"))
        try Data("new".utf8).write(to:plan.staged.appendingPathComponent("marker"))
        try UpdateTransaction.swap(plan)
        try SelfTests.require(try String(contentsOf:target.appendingPathComponent("marker"))=="new","In-place update atomically replaces application files")
        try SelfTests.require(try String(contentsOf:plan.staged.appendingPathComponent("marker"))=="old","Previous version remains available for rollback")
        try UpdateTransaction.swap(plan)
        try SelfTests.require(try String(contentsOf:target.appendingPathComponent("marker"))=="old","Rollback restores the previous application")
        try fm.removeItem(at:plan.staged)
        do {try UpdateTransaction.swap(plan);throw UpdateFailure(message:"Missing update unexpectedly installed")}
        catch is POSIXError {try SelfTests.require(try String(contentsOf:target.appendingPathComponent("marker"))=="old","Failed replacement leaves the installed application intact")}
        let archive=temporary.appendingPathComponent("update.zip")
        // A minimal stored ZIP fixture, including Unix file attributes and a local header.
        func zip(_ names:[String],mode:Int=0o100644,localName:String?=nil)throws {
            var data=Data(),central=Data()
            func number(_ value:Int,_ size:Int,_ output:inout Data){for shift in 0..<size {output.append(UInt8((value>>(shift*8))&255))}}
            for name in names {
                let bytes=Data(name.utf8),local=Data((localName ?? name).utf8),offset=data.count
                number(0x04034b50,4,&data);number(20,2,&data);number(0,2,&data);number(0,2,&data)
                for _ in 0..<4 {number(0,2,&data)};number(0,4,&data);number(0,4,&data)
                number(local.count,2,&data);number(0,2,&data);data.append(local)
                number(0x02014b50,4,&central);number(0x0314,2,&central);number(20,2,&central)
                for _ in 0..<4 {number(0,2,&central)}
                for _ in 0..<3 {number(0,4,&central)}
                number(bytes.count,2,&central);for _ in 0..<4 {number(0,2,&central)}
                number(mode<<16,4,&central);number(offset,4,&central);central.append(bytes)
            }
            let start=data.count;data.append(central)
            number(0x06054b50,4,&data);number(0,2,&data);number(0,2,&data)
            number(names.count,2,&data);number(names.count,2,&data);number(central.count,4,&data);number(start,4,&data);number(0,2,&data)
            try data.write(to:archive)
        }
        try zip(["Govori.app/Contents/test"]);try UpdateTransaction.validateArchive(archive)
        try SelfTests.require(true,"Safe update archive accepted before extraction")
        for (name,mode,local,label) in [
            ("Govori.app/../../escape",0o100644,nil as String?,"Traversal archive rejected"),
            ("Govori.app/Contents/link",0o120777,nil,"Symlink archive rejected"),
            ("Other.app/Contents/test",0o100644,nil,"Unexpected archive root rejected"),
            ("Govori.app/Contents/test",0o100644,"../outside-local-header","Conflicting local ZIP path rejected")
        ] {
            try zip([name],mode:mode,localName:local)
            var rejected=false;do {try UpdateTransaction.validateArchive(archive)}catch{rejected=true}
            try SelfTests.require(rejected,label)
        }
        try zip(["Govori.app/Contents/test","Govori.app/Contents/TEST"])
        var rejected=false;do{try UpdateTransaction.validateArchive(archive)}catch{rejected=true}
        try SelfTests.require(rejected,"Case-colliding update paths rejected")
    }
}
