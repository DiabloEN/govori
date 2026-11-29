import Foundation
import AppKit

@main struct GovoriUpdater {
    @MainActor static func launch(_ plan:UpdatePlan,arguments:[String]) async throws -> NSRunningApplication {
        let config=NSWorkspace.OpenConfiguration();config.arguments=arguments;config.createsNewApplicationInstance=true
        return try await NSWorkspace.shared.openApplication(at:plan.application,configuration:config)
    }
    static func main() async {
        guard CommandLine.arguments.count==2 else{exit(2)}
        let planURL=URL(fileURLWithPath:CommandLine.arguments[1])
        var plan:UpdatePlan?,swapped=false
        var newApp:NSRunningApplication?
        do {
            let value=try JSONDecoder().decode(UpdatePlan.self,from:Data(contentsOf:planURL));plan=value
            try value.validatePaths()
            guard value.hostPID>1,let host=NSRunningApplication(processIdentifier:value.hostPID),host.bundleURL?.standardizedFileURL==value.application.standardizedFileURL else {
                throw UpdateFailure(message:"The application being updated is not running")
            }
            try UpdateTransaction.validateBundle(value.staged,version:value.version)
            try Data(value.token.utf8).write(to:value.ready,options:.atomic)
            let deadline=Date().addingTimeInterval(60)
            while !host.isTerminated {
                guard Date()<deadline else{throw UpdateFailure(message:"The application did not close; update cancelled")}
                try await Task.sleep(nanoseconds:100_000_000)
            }
            try UpdateTransaction.swap(value);swapped=true
            newApp=try await launch(value,arguments:["--update-plan",planURL.path])
            let launchDeadline=Date().addingTimeInterval(45)
            while (try? String(contentsOf:value.launched,encoding:.utf8)) != value.token {
                guard Date()<launchDeadline,newApp?.isTerminated != true else{throw UpdateFailure(message:"The new version did not start; restoring the previous version")}
                try await Task.sleep(nanoseconds:100_000_000)
            }
            try? FileManager.default.removeItem(at:value.root)
            exit(0)
        }catch{
            print("Update failed: \(error.localizedDescription)")
            if let plan,swapped {
                if let newApp,!newApp.isTerminated {
                    _=newApp.terminate()
                    let deadline=Date().addingTimeInterval(5)
                    while !newApp.isTerminated && Date()<deadline {try? await Task.sleep(nanoseconds:100_000_000)}
                    if !newApp.isTerminated {_=newApp.forceTerminate()}
                }
                do {
                    try UpdateTransaction.swap(plan)
                    _=try await launch(plan,arguments:["--update-failed"])
                    try? FileManager.default.removeItem(at:plan.root)
                }catch{print("Recovery files retained at \(plan.root.path)")}
            } else if let plan, (try? plan.validatePaths()) != nil,
                      NSRunningApplication(processIdentifier:plan.hostPID)?.isTerminated != false {
                // A failed swap leaves the original bundle intact, but its process has
                // already quit. Reopen it so an installation error never strands the user.
                do {
                    _=try await launch(plan,arguments:["--update-failed"])
                    try? FileManager.default.removeItem(at:plan.root)
                } catch {print("Recovery files retained at \(plan.root.path)")}
            }
            exit(1)
        }
    }
}
