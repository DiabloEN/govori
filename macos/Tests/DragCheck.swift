// Compile as main.swift with Sources/*.swift except Sources/main.swift.
// This manual harness uses the production DropWebView and a real file URL drag.
import AppKit
import WebKit

@MainActor final class FileDragSource: NSButton, NSDraggingSource {
    var file: URL!
    var events:[String]=[]
    override var stringValue:String { get {title} set {title=newValue} }
    override func acceptsFirstMouse(for event:NSEvent?)->Bool {true}
    override func mouseDown(with event:NSEvent) {}
    override func mouseDragged(with event: NSEvent) {
        events=[];stringValue="DRAG STARTED — release over the drop area"
        let pasteboard=NSPasteboardItem();pasteboard.setString(file.absoluteString,forType:.fileURL)
        let item=NSDraggingItem(pasteboardWriter:pasteboard)
        item.setDraggingFrame(bounds,contents:NSWorkspace.shared.icon(forFile:file.path))
        beginDraggingSession(with:[item],event:event,source:self)
    }
    func draggingSession(_ session:NSDraggingSession,sourceOperationMaskFor context:NSDraggingContext)->NSDragOperation { .copy }
    func draggingSession(_ session:NSDraggingSession,endedAt point:NSPoint,operation:NSDragOperation) {
        if !title.hasPrefix("PASS:"),let window {let p=window.convertPoint(fromScreen:point); let hit=window.contentView?.hitTest(p); title="DROP: \(operation.rawValue), local \(Int(p.x)), \(Int(p.y)), hit \(String(describing:hit)), \(events.joined(separator:","))"}
    }
}
@MainActor final class DragCheck: NSObject, NSApplicationDelegate, WKNavigationDelegate {
    var window:NSWindow!
    func webView(_ webView:WKWebView,didFinish navigation:WKNavigation!){(webView as? DropWebView)?.routeFileDrops()}
    func applicationDidFinishLaunching(_ notification:Notification) {
        window=NSWindow(contentRect:NSRect(x:0,y:0,width:1160,height:800),styleMask:[.titled,.closable],backing:.buffered,defer:false)
        window.title="Govori — native drag check"
        window.level = .floating
        let root=NSView(frame:NSRect(x:0,y:0,width:1160,height:800))
        let source=FileDragSource(frame:NSRect(x:20,y:755,width:1120,height:35))
        source.stringValue="DRAG THIS TEST FILE INTO THE APPLICATION BELOW"
        source.bezelStyle = .regularSquare; source.contentTintColor = .systemBlue
        source.file=URL(fileURLWithPath:"/private/tmp/Govori-QA/Test-speech.wav")
        let web=DropWebView(frame:NSRect(x:0,y:0,width:1160,height:745))
        web.navigationDelegate=self
        web.unregisterDraggedTypes()
        web.dragDiagnostic={source.events.append($0)}
        web.acceptFiles={urls in source.stringValue="PASS: native file drag accepted — \(urls.map(\.lastPathComponent).joined(separator:", "))";print("PASS: native drag reached production DropWebView")}
        root.addSubview(DropHost(web:web));root.addSubview(source);window.contentView=root
        let resources=Bundle.main.resourceURL!
        web.loadFileURL(resources.appendingPathComponent("index.html"),allowingReadAccessTo:resources)
        window.center();window.makeKeyAndOrderFront(nil);NSApp.activate(ignoringOtherApps:true)
    }
    func applicationShouldTerminateAfterLastWindowClosed(_ sender:NSApplication)->Bool {true}
}
MainActor.assumeIsolated {
    let app=NSApplication.shared,delegate=DragCheck();app.delegate=delegate;app.setActivationPolicy(.regular)
    withExtendedLifetime(delegate){app.run()}
}
