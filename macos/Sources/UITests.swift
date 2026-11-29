import AppKit
import WebKit

@MainActor final class UITestHost:NSObject,WKNavigationDelegate,WKScriptMessageHandler {
    var continuation:CheckedContinuation<Void,Error>?
    var messages:[[String:Any]]=[]
    func userContentController(_ userContentController:WKUserContentController,didReceive message:WKScriptMessage){if let value=message.body as? [String:Any]{messages.append(value)}}
    func webView(_ webView:WKWebView,didFinish navigation:WKNavigation!){continuation?.resume();continuation=nil}
    func webView(_ webView:WKWebView,didFail navigation:WKNavigation!,withError error:Error){continuation?.resume(throwing:error);continuation=nil}
    func webView(_ webView:WKWebView,didFailProvisionalNavigation navigation:WKNavigation!,withError error:Error){continuation?.resume(throwing:error);continuation=nil}
}
@MainActor enum UITests {
    static func run(output:URL) async throws {
        try FileManager.default.createDirectory(at:output,withIntermediateDirectories:true)
        let host=UITestHost(),config=WKWebViewConfiguration();config.userContentController.add(host,name:"govori")
        let web=DropWebView(frame:NSRect(x:0,y:0,width:1160,height:800),configuration:config);web.navigationDelegate=host
        let window=NSWindow(contentRect:web.frame,styleMask:[.titled],backing:.buffered,defer:false);let dropHost=DropHost(web:web);window.contentView=dropHost;window.orderBack(nil)
        defer{window.orderOut(nil);config.userContentController.removeScriptMessageHandler(forName:"govori")}
        try await withCheckedThrowingContinuation{(continuation:CheckedContinuation<Void,Error>) in host.continuation=continuation;let resource=Bundle.main.resourceURL!;web.loadFileURL(resource.appendingPathComponent("index.html"),allowingReadAccessTo:resource)}
        let fixture: [String:Any] = ["ui":"ru","engine":"cloud","model":"gpt-transcribe","language":"auto","models":["gpt-transcribe","whisper-1"],"localModel":"base","localModels":[["code":"base","label":"base · 142 MiB"]],"selected":"sample","busy":false,"recording":false,"paused":false,"playerID":"sample","playing":false,"position":8,"duration":28,"status":"Готово","recordSeconds":0,"entries":[["id":"sample","path":"/tmp/test.wav","name":"REC 01","owned":true,"date":"29.11.26 · 16:25","live":false,"text":"Тестовая расшифровка.","engine":"Whisper base · Metal","transcripts":[["id":"local","text":"Тестовая расшифровка.\n\nВторая строка для сравнения.","engine":"Whisper base · Metal"],["id":"cloud","text":"Тестовая расшифровка OpenAI.","engine":"OpenAI · gpt-transcribe"]]]]]
        let json=String(data:try JSONSerialization.data(withJSONObject:fixture),encoding:.utf8)!
        try await web.evaluateJavaScript("window.receiveState(\(json))")
        try await web.evaluateJavaScript("window.receiveState({...state,updateBusy:true,updatePhase:'download',updatePercent:42,updateVersion:'macos-v1.6.10.4'})")
        try SelfTests.require(try await web.evaluateJavaScript("document.getElementById('update').textContent==='Скачиваем 42%' && document.getElementById('record').disabled && document.getElementById('dropzone').disabled") as? Bool ?? false,"Update button shows download percentage and prevents new audio work")
        try await web.evaluateJavaScript("window.receiveState({...state,updatePhase:'install'})")
        try SelfTests.require(try await web.evaluateJavaScript("document.getElementById('update').textContent==='Устанавливаем…'") as? Bool ?? false,"Installing state stays in the update button")
        try await web.evaluateJavaScript("window.receiveState(\(json))")
        web.routeFileDrops();try await Task.sleep(nanoseconds:100_000_000)
        let drop=try await web.evaluateJavaScript("(()=>{const r=document.getElementById('dropzone').getBoundingClientRect();return [r.x+r.width/2,r.y+r.height/2]})()") as! [Double]
        let point=NSPoint(x:drop[0],y:web.isFlipped ? drop[1] : web.bounds.height-drop[1])
        let hitPoint=web.convert(point,to:dropHost.superview)
        try SelfTests.require(dropHost.hitTest(hitPoint) is FileDropTarget,"File drop area hits the native receiver above WebKit")
        let valid=try await web.evaluateJavaScript("""
        (()=>{ const row=document.querySelector('.entry-top').getBoundingClientRect(),p=document.querySelector('.player').getBoundingClientRect(),hero=document.querySelector('.hero').getBoundingClientRect(),toolbar=document.querySelector('.toolbar').getBoundingClientRect(); return p.top>=row.top && p.bottom<=row.bottom+1 && hero.bottom<=toolbar.top && document.querySelectorAll('.entry-transcript').length===2; })()
        """) as? Bool ?? false
        try SelfTests.require(valid,"Inline player, two transcript branches and non-overlapping hero")
        let stable=try await web.evaluateJavaScript("""
        (()=>{const button=document.querySelector('.entry button');const reordered=state.entries.map(e=>Object.fromEntries(Object.entries(e).reverse()));window.receiveState({...state,entries:reordered,position:8.25});return button===document.querySelector('.entry button');})()
        """) as? Bool ?? false
        try SelfTests.require(stable,"Timer updates preserve live buttons and slider during pointer interaction")
        try await web.evaluateJavaScript("document.getElementById('uiLanguage').click()")
        let menu=try await web.evaluateJavaScript("!document.getElementById('uiLanguageMenu').hidden && document.documentElement.lang==='ru' && document.querySelectorAll('#uiLanguageMenu button').length===2") as? Bool ?? false
        try SelfTests.require(menu,"Language button opens RU/EN menu without switching immediately")
        try await web.evaluateJavaScript("document.querySelectorAll('#uiLanguageMenu button')[1].click()")
        try await Task.sleep(nanoseconds:50_000_000)
        try SelfTests.require(host.messages.contains{($0["action"] as? String)=="ui" && ($0["value"] as? String)=="en"},"Explicit language choice reaches native bridge")
        try await web.evaluateJavaScript("document.getElementById('model').click()")
        let modelMenu=try await web.evaluateJavaScript("document.querySelectorAll('.choice-menu .choice-option').length===2 && document.querySelector('select')===null") as? Bool ?? false
        try SelfTests.require(modelMenu,"Model menu uses app styling, no native HTML select")
        try await snapshot(web,to:output.appendingPathComponent("ru-player-model-menu.png"))
        try await web.evaluateJavaScript("closeMenu();document.querySelector('.transcript-link').click()")
        let text=try await web.evaluateJavaScript("document.getElementById('transcript').value") as? String
        try SelfTests.require(text?.contains("Вторая строка")==true,"Transcript version opens the correct text")
        try await web.evaluateJavaScript("document.getElementById('version').click();document.querySelectorAll('.choice-menu button')[1].click()")
        let second=try await web.evaluateJavaScript("document.getElementById('transcript').value") as? String
        try SelfTests.require(second=="Тестовая расшифровка OpenAI.","Comparison switches between preserved local and cloud versions")
        try await snapshot(web,to:output.appendingPathComponent("transcript.png"))
        web.routeFileDrops();try await Task.sleep(nanoseconds:50_000_000)
        try SelfTests.require(dropHost.target.isHidden,"Native drop receiver does not intercept the transcript dialog")
        try await web.evaluateJavaScript("document.getElementById('closeTranscript').click();document.querySelector('.transcript-link').click()")
        let closeOutline=try await web.evaluateJavaScript("getComputedStyle(document.getElementById('closeTranscript')).outlineStyle") as? String
        try SelfTests.require(closeOutline=="none","Reopening a transcript leaves no focus outline on its close button")
        try await web.evaluateJavaScript("document.getElementById('closeTranscript').click();window.receiveState({...state,ui:'en',recording:true,paused:false,recordSeconds:19,playerID:'',entries:state.entries.map(e=>({...e,live:true}))})")
        let live=try await web.evaluateJavaScript("document.querySelector('.entry-icon.live')!==null && document.getElementById('liveTime').textContent==='00:19' && !document.getElementById('recordingPanel').hidden") as? Bool ?? false
        try SelfTests.require(live,"Live recording appears immediately with timer and EN labels")
        try await snapshot(web,to:output.appendingPathComponent("en-recording.png"))
        try await web.evaluateJavaScript("window.receiveState({...state,ui:'en',recording:false,entries:[]})")
        try await snapshot(web,to:output.appendingPathComponent("en-idle.png"))
        // Capture exact upstream keyframes as standalone images for visual review.
        for (mode,tick) in [("transcribing",0),("transcribing",12),("transcribing",23),("transcribing",37),("recording",9),("recording",32),("recording",53)] {
            let result=try await web.evaluateJavaScript("window.drawCassetteFrame('\(mode)',\(tick));document.getElementById('cassette').toDataURL('image/png')") as! String
            let data=Data(base64Encoded:String(result.split(separator:",",maxSplits:1)[1]))!
            try data.write(to:output.appendingPathComponent("cassette-\(mode)-\(tick).png"))
        }
        print("UI SNAPSHOTS: \(output.path)")
    }
    static func snapshot(_ web:WKWebView,to url:URL) async throws {
        let image=try await web.takeSnapshot(configuration:nil)
        guard let tiff=image.tiffRepresentation,let bitmap=NSBitmapImageRep(data:tiff),let png=bitmap.representation(using:.png,properties:[:]) else{throw failure("Snapshot failed","Snapshot failed")}
        try png.write(to:url)
    }
}
