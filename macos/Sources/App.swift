import AppKit
import WebKit
import AVFoundation
import UniformTypeIdentifiers

@MainActor
final class FileDropTarget:NSView {
    weak var web:DropWebView?
    static var types:[NSPasteboard.PasteboardType] { [.fileURL,.URL,NSPasteboard.PasteboardType("NSFilenamesPboardType")]+NSFilePromiseReceiver.readableDraggedTypes.map{NSPasteboard.PasteboardType($0)} }
    override var isOpaque:Bool {false}
    override func acceptsFirstMouse(for event:NSEvent?)->Bool {true}
    static func files(_ board:NSPasteboard)->[URL] {
        var urls=(board.readObjects(forClasses:[NSURL.self],options:[.urlReadingFileURLsOnly:true]) as? [URL]) ?? []
        for item in board.pasteboardItems ?? [] {
            if let value=item.string(forType:.fileURL) ?? item.string(forType:.URL),let url=URL(string:value),url.isFileURL {urls.append(url)}
        }
        if let paths=board.propertyList(forType:NSPasteboard.PasteboardType("NSFilenamesPboardType")) as? [String] {urls += paths.map{URL(fileURLWithPath:$0)}}
        var seen=Set<String>();return urls.filter{seen.insert($0.standardizedFileURL.absoluteString).inserted}
    }
    static func accepts(_ board:NSPasteboard)->Bool {!files(board).isEmpty || board.canReadObject(forClasses:[NSFilePromiseReceiver.self],options:nil)}
    override func draggingEntered(_ sender: NSDraggingInfo) -> NSDragOperation {
        let valid = Self.accepts(sender.draggingPasteboard)
        web?.dragDiagnostic?("entered=\(valid)")
        web?.evaluateJavaScript("window.setDragging?.(\(valid))")
        return valid ? .copy : []
    }
    override func draggingUpdated(_ sender:NSDraggingInfo)->NSDragOperation {Self.accepts(sender.draggingPasteboard) ? .copy : []}
    override func draggingExited(_ sender:NSDraggingInfo?){web?.evaluateJavaScript("window.setDragging?.(false)")}
    override func prepareForDragOperation(_ sender:NSDraggingInfo)->Bool {Self.accepts(sender.draggingPasteboard)}
    override func performDragOperation(_ sender: NSDraggingInfo) -> Bool {
        web?.evaluateJavaScript("window.setDragging?.(false)")
        web?.dragDiagnostic?("perform")
        let urls=Self.files(sender.draggingPasteboard)
        if !urls.isEmpty {web?.acceptFiles?(urls);return true}
        guard let promises=sender.draggingPasteboard.readObjects(forClasses:[NSFilePromiseReceiver.self],options:nil) as? [NSFilePromiseReceiver],!promises.isEmpty else{return false}
        do {
            let destination=try Store.directory("imports").appendingPathComponent(UUID().uuidString,isDirectory:true)
            try FileManager.default.createDirectory(at:destination,withIntermediateDirectories:true)
            for promise in promises {
                promise.receivePromisedFiles(atDestination:destination,options:[:],operationQueue:OperationQueue.main){ [weak self] url,error in
                    Task { @MainActor in
                        if let error {self?.web?.dropError?(error)}
                        else if url.standardizedFileURL.path.hasPrefix(destination.path+"/") {self?.web?.acceptFiles?([url])}
                    }
                }
            }
            return true
        }catch{web?.dropError?(error);return false}
    }
    override func mouseDown(with event:NSEvent){web?.chooseFiles?()}
    override func resetCursorRects(){addCursorRect(bounds,cursor:.pointingHand)}
    override func updateTrackingAreas(){
        super.updateTrackingAreas();for area in trackingAreas {removeTrackingArea(area)}
        addTrackingArea(NSTrackingArea(rect:bounds,options:[.activeInKeyWindow,.mouseMoved,.mouseEnteredAndExited,.inVisibleRect],owner:self,userInfo:nil))
    }
    override func mouseMoved(with event:NSEvent){
        guard let web else{return};let p=web.convert(event.locationInWindow,from:nil),y=web.isFlipped ? p.y : web.bounds.height-p.y
        web.evaluateJavaScript("document.dispatchEvent(new PointerEvent('pointermove',{clientX:\(p.x),clientY:\(y),bubbles:true}))")
    }
}

// Native siblings keep WebKit's private drag destination out of the upload area.
@MainActor final class DropHost:NSView {
    let web:DropWebView
    let target=FileDropTarget()
    override var isFlipped:Bool {true}
    init(web:DropWebView) {
        self.web=web;super.init(frame:web.frame)
        web.frame=bounds;web.autoresizingMask=[.width,.height]
        target.web=web;target.registerForDraggedTypes(FileDropTarget.types)
        web.dropTarget=target
        addSubview(web);addSubview(target,positioned:.above,relativeTo:web)
        registerForDraggedTypes(FileDropTarget.types)
    }
    required init?(coder:NSCoder){nil}
    override func hitTest(_ point:NSPoint)->NSView? {
        let local=convert(point,from:superview)
        if !target.isHidden,target.frame.contains(local){return target}
        return super.hitTest(point)
    }
    override func draggingEntered(_ sender:NSDraggingInfo)->NSDragOperation {target.isHidden ? [] : target.draggingEntered(sender)}
    override func draggingUpdated(_ sender:NSDraggingInfo)->NSDragOperation {target.isHidden ? [] : target.draggingUpdated(sender)}
    override func draggingExited(_ sender:NSDraggingInfo?){target.draggingExited(sender)}
    override func prepareForDragOperation(_ sender:NSDraggingInfo)->Bool {!target.isHidden && target.prepareForDragOperation(sender)}
    override func performDragOperation(_ sender:NSDraggingInfo)->Bool {!target.isHidden && target.performDragOperation(sender)}
}
@MainActor final class DropWebView:WKWebView {
    var acceptFiles:(([URL])->Void)?
    var chooseFiles:(()->Void)?
    var dropError:((Error)->Void)?
    var dragDiagnostic:((String)->Void)?
    weak var dropTarget:FileDropTarget?
    func routeFileDrops(){
        guard window != nil,dropTarget != nil else{return}
        evaluateJavaScript("(()=>{const e=document.getElementById('dropzone');if(!e||e.hidden||e.disabled||document.querySelector('dialog[open]'))return null;const r=e.getBoundingClientRect();return [r.x,r.y,r.width,r.height]})()") { [weak self] value,_ in
            guard let self,let target=self.dropTarget else{return}
            guard let rect=value as? [Double],rect.count==4 else{target.isHidden=true;return}
            let frame=NSRect(x:rect[0],y:rect[1],width:rect[2],height:rect[3])
            if target.frame != frame {target.frame=frame};target.isHidden=false
        }
    }
    override func layout(){super.layout();routeFileDrops()}
}

@MainActor
final class AppDelegate: NSObject, NSApplicationDelegate, NSWindowDelegate, WKScriptMessageHandler, WKNavigationDelegate {
    var window: NSWindow!
    var web: DropWebView!
    var entries: [Entry] = []
    var selected = ""
    var ui = UserDefaults.standard.string(forKey: "ui") ?? "ru"
    var engine = UserDefaults.standard.string(forKey: "engine") ?? "cloud"
    var model = UserDefaults.standard.string(forKey: "model") ?? "gpt-transcribe"
    var language = UserDefaults.standard.string(forKey: "language") ?? "auto"
    var localModelName=UserDefaults.standard.string(forKey:"localModel") ?? "base"
    var models=UserDefaults.standard.stringArray(forKey:"models") ?? ["gpt-transcribe","gpt-4o-mini-transcribe","gpt-4o-transcribe","whisper-1"]
    var availableUpdate:GitHubRelease?
    var updateBusy=false
    var updatePhase=""
    var updatePercent=0
    var updateRestarting=false
    var updateTask:Task<Void,Never>?
    var status = ""
    var busy = false
    var task: Task<Void, Never>?
    var player: AVPlayer?
    var playerID = ""
    var playbackTask: Task<Void, Never>?
    var playbackDirectory: URL?
    var playerFailure: NSObjectProtocol?
    var playerEnd: NSObjectProtocol?
    var recorder: MicrophoneRecorder?
    var microphoneUID = UserDefaults.standard.string(forKey: "microphoneUID") ?? ""
    var recordingURL: URL?
    var recordingID = ""
    var paused = false
    var timer: Timer?
    var pageReady = false
    var selfTest = false
    func tr(_ ru: String, _ en: String) -> String { ui == "ru" ? ru : en }

    func applicationDidFinishLaunching(_ notification: Notification) {
        if CommandLine.arguments.contains("--self-test") {
            selfTest = true
            Task { await SelfTests.run(); NSApp.terminate(nil) }
            return
        }
        do { entries = try Store.load(); selected = entries.first?.id ?? "" } catch { status = tr("Не удалось прочитать историю. Исходный файл сохранён.", "Could not read history. The original library file is preserved.") }
        let config = WKWebViewConfiguration()
        config.userContentController.add(self, name: "govori")
        web = DropWebView(frame: .zero, configuration: config)
        web.navigationDelegate = self
        web.unregisterDraggedTypes()
        web.acceptFiles = { [weak self] urls in self?.addFiles(urls) }
        web.chooseFiles = { [weak self] in self?.chooseFiles() }
        web.dropError = { [weak self] error in self?.show(error) }
        window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 1160, height: 800), styleMask: [.titled, .closable, .miniaturizable, .resizable], backing: .buffered, defer: false)
        window.minSize = NSSize(width: 940, height: 720)
        window.title = tr("ГОВОРИ!", "SPEAK!")
        window.backgroundColor = NSColor(red: 245/255, green: 240/255, blue: 228/255, alpha: 1)
        window.contentView = DropHost(web:web); window.delegate = self; window.center(); window.makeKeyAndOrderFront(nil)
        let resource = Bundle.main.resourceURL!
        web.loadFileURL(resource.appendingPathComponent("index.html"), allowingReadAccessTo: resource)
        if CommandLine.arguments.contains("--update-failed"){status=tr("Обновление не запустилось. Предыдущая версия восстановлена.","The update did not start. Your previous version was restored.")}
        makeMenu()
        Task { await checkUpdates() }; Task { await refreshModels() }
        Timer.scheduledTimer(withTimeInterval:1800,repeats:true) { [weak self] _ in Task { @MainActor in await self?.checkUpdates() } }
        timer = Timer.scheduledTimer(withTimeInterval: 0.25, repeats: true) { [weak self] _ in Task { @MainActor in self?.emit() } }
        NSApp.activate(ignoringOtherApps: true)
        if let i = CommandLine.arguments.firstIndex(of: "--open"), CommandLine.arguments.count > i + 1 {
            addFiles([URL(fileURLWithPath: CommandLine.arguments[i+1])])
        }
    }
    func makeMenu() {
        let main = NSMenu(); let appItem = NSMenuItem(); let app = NSMenu()
        app.addItem(withTitle: tr("О ГОВОРИ!", "About SPEAK!"), action: #selector(about), keyEquivalent: "")
        app.addItem(.separator()); app.addItem(withTitle: tr("Завершить ГОВОРИ!", "Quit SPEAK!"), action: #selector(NSApplication.terminate(_:)), keyEquivalent: "q")
        appItem.submenu = app; main.addItem(appItem)
        let file = NSMenuItem(title: tr("Файл", "File"), action: nil, keyEquivalent: ""); let fileMenu = NSMenu()
        fileMenu.addItem(withTitle: tr("Добавить файлы…", "Add files…"), action: #selector(chooseFiles), keyEquivalent: "o")
        file.submenu = fileMenu; main.addItem(file)
        let edit = NSMenuItem(title: tr("Правка", "Edit"), action: nil, keyEquivalent: ""); let editMenu = NSMenu()
        for (ru,en,selector,key) in [("Вырезать","Cut","cut:","x"),("Копировать","Copy","copy:","c"),("Вставить","Paste","paste:","v"),("Выбрать всё","Select All","selectAll:","a")] {
            editMenu.addItem(withTitle: tr(ru,en), action: Selector(selector), keyEquivalent: key)
        }
        edit.submenu = editMenu; main.addItem(edit); NSApp.mainMenu = main
    }
    @objc func about() {
        let a = NSAlert(); a.messageText = tr("ГОВОРИ! для Apple Silicon", "SPEAK! for Apple Silicon")
        a.informativeText = "\(Updater.currentVersion) · macOS arm64\nOpenAI API · Whisper / Metal\nMIT · DiabloEN/speak"; a.runModal()
    }
    func emit() {
        guard pageReady else { return }
        let duration = player?.currentItem?.duration.seconds ?? 0
        let position = player?.currentTime().seconds ?? 0
        let formatter=DateFormatter(); formatter.dateFormat="dd.MM.yy · HH:mm"
        let rows: [[String: Any]] = entries.map { entry in
            var row:[String:Any]=["id":entry.id,"path":entry.path,"name":entry.name,"text":entry.text,"engine":entry.engine]
            row["audioRemoved"]=entry.audioRemoved ?? false;row["owned"]=entry.owned;row["date"]=formatter.string(from:entry.created);row["live"]=entry.id==recordingID
            row["transcripts"]=entry.versions.map { ["id":$0.id,"text":$0.text,"engine":$0.engine] }
            return row
        }
        var state: [String: Any] = [:]
        state["models"]=models;state["localModel"]=localModelName
        state["localModels"]=LocalWhisper.models.map{["code":$0.name,"label":$0.label]}
        state["updateVersion"]=availableUpdate?.tag_name ?? "";state["updateBusy"]=updateBusy;state["updatePhase"]=updatePhase;state["updatePercent"]=updatePercent
        state["ui"]=ui; state["engine"]=engine; state["model"]=model; state["language"]=language
        state["status"]=status; state["entries"]=rows; state["selected"]=selected
        state["busy"]=busy; state["recording"]=recorder != nil; state["paused"]=paused
        state["recordSeconds"]=recorder?.currentTime ?? 0
        state["playerID"]=playerID; state["playing"]=(player?.rate ?? 0) != 0
        state["position"]=position.isFinite ? position : 0
        state["duration"]=duration.isFinite ? duration : 0
        guard let data = try? JSONSerialization.data(withJSONObject: state, options: [.sortedKeys]), let json = String(data: data, encoding: .utf8) else { return }
        web.evaluateJavaScript("window.receiveState?.(\(json))") { [weak self] _,_ in self?.web.routeFileDrops() }
    }
    func show(_ error: Error) {
        if error is CancellationError || (error as? URLError)?.code == .cancelled { status = tr("Отменено", "Cancelled"); emit(); return }
        if let e = error as? AppFailure { status = tr(e.ru,e.en) } else { status = error.localizedDescription }
        emit()
        let alert = NSAlert(); alert.messageText = tr("Не удалось выполнить действие", "Could not complete the action"); alert.informativeText = status
        alert.beginSheetModal(for: window)
    }
    func persist() { do { try Store.save(entries) } catch { show(error) } }
    func userContentController(_ userContentController: WKUserContentController, didReceive message: WKScriptMessage) {
        guard message.frameInfo.isMainFrame, message.webView === web, let body = message.body as? [String: Any], let action = body["action"] as? String else { return }
        let value = body["value"] as? String ?? "", id = body["id"] as? String ?? ""
        if updateBusy && !["ready","modal"].contains(action){return}
        switch action {
        case "ready":
            pageReady = true; web.routeFileDrops()
            if let index=CommandLine.arguments.firstIndex(of:"--update-plan"),CommandLine.arguments.count>index+1 {
                do {try UpdateTransaction.acknowledge(planURL:URL(fileURLWithPath:CommandLine.arguments[index+1]),currentBundle:Bundle.main.bundleURL)}
                catch {status=tr("Не удалось подтвердить запуск обновления.","Could not confirm update startup.")}
            }
        case "modal": web.routeFileDrops(); return
        case "choose": chooseFiles()
        case "ui": if ["ru","en"].contains(value) { ui=value; UserDefaults.standard.set(ui,forKey:"ui"); window.title=tr("ГОВОРИ!","SPEAK!"); makeMenu() }
        case "engine": if !busy && recorder == nil && ["cloud","local"].contains(value) { engine=value; UserDefaults.standard.set(value,forKey:"engine") }
        case "model": if !busy && models.contains(value) { model=value; UserDefaults.standard.set(value,forKey:"model") }
        case "localModel": if !busy && LocalWhisper.models.contains(where:{$0.name==value}) {localModelName=value;UserDefaults.standard.set(value,forKey:"localModel")}
        case "update": installUpdate()
        case "language": if !busy && ["auto","ru","en"].contains(value) { language=value; UserDefaults.standard.set(value,forKey:"language") }
        case "microphones":
            if !busy && recorder == nil {
                let devices=Microphones.available().map{["code":$0.uid,"label":$0.name]}
                let payload:[String:Any] = ["devices":devices,"selected":microphoneUID]
                if let data=try? JSONSerialization.data(withJSONObject:payload),let json=String(data:data,encoding:.utf8){ web.evaluateJavaScript("window.receiveMicrophones(\(json))") }
            }
        case "microphone":
            if !busy && recorder == nil { microphoneUID=value; UserDefaults.standard.set(value,forKey:"microphoneUID") }
        case "key": if !busy { editKey() }
        case "select": if !busy { selected=id }
        case "transcribe": transcribe()
        case "cancel": task?.cancel(); status=tr("Отменяю…","Cancelling…")
        case "record": if recorder != nil { stopRecording() } else if !busy { Task { await startRecording() } }
        case "pause": if let recorder { if paused { if recorder.record() { paused=false } } else { recorder.pause(); paused=true } }
        case "play": if recorder == nil { play(id) }
        case "closePlayer": closePlayer()
        case "seek": if let seconds = body["seconds"] as? Double, seconds.isFinite, seconds >= 0 { player?.seek(to: CMTime(seconds: seconds, preferredTimescale: 600)) }
        case "remove": remove(id)
        case "copy": if let entry=entries.first(where:{$0.id==id}) { NSPasteboard.general.clearContents(); NSPasteboard.general.setString(entry.versions.first(where:{$0.id==(body["version"] as? String)})?.text ?? entry.text,forType:.string); status=tr("Текст скопирован", "Text copied") }
        case "export": export(id,version:body["version"] as? String)
        case "deleteTranscript": deleteTranscript(id,version:body["version"] as? String ?? "")
        default: break
        }
        emit()
    }
    func webView(_ webView: WKWebView, decidePolicyFor navigationAction: WKNavigationAction, decisionHandler: @escaping (WKNavigationActionPolicy) -> Void) {
        let url = navigationAction.request.url
        decisionHandler(url?.isFileURL == true && url!.standardizedFileURL.path.hasPrefix(Bundle.main.resourceURL!.path + "/") ? .allow : .cancel)
    }
    @objc func chooseFiles() {
        guard !busy && !updateBusy && recorder == nil else { return }
        let panel=NSOpenPanel(); panel.allowsMultipleSelection=true; panel.canChooseDirectories=false
        panel.allowedContentTypes=[.audio,.movie,.data]; panel.message=tr("Выберите аудио или видео", "Choose audio or video")
        panel.beginSheetModal(for: window) { [weak self] result in if result == .OK { self?.addFiles(panel.urls) } }
    }
    func addFiles(_ urls: [URL]) {
        guard !busy && !updateBusy && recorder == nil else { return }
        var count=0,existing=0,rejected:[String]=[]
        for original in urls.reversed() {
            let url=original.standardizedFileURL
            guard url.isFileURL, LibraryImport.extensions.contains(url.pathExtension.lowercased()), FileManager.default.isReadableFile(atPath:url.path),
                  (try? url.resourceValues(forKeys:[.isRegularFileKey]).isRegularFile)==true else { rejected.append(url.lastPathComponent);continue }
            if LibraryImport.moveToTop(url,in:&entries){count+=1}else{existing+=1}
            selected=entries[0].id
        }
        if count+existing>0 {
            if count+existing>1 {selected=""}; persist()
            status=count>0 ? tr("Добавлено файлов: \(count)","Files added: \(count)") : tr("Файл уже в списке — поднят наверх", "File already listed — moved to the top")
        }
        if !rejected.isEmpty {
            status=(count+existing>0 ? status+". " : "")+tr("Не удалось добавить: ","Could not add: ")+rejected.joined(separator:", ")+tr(". Проверьте, что файл скачан и содержит аудио или видео.",". Check that the file is downloaded and contains audio or video.")
        }
        emit()
    }
    func editKey() {
        let alert=NSAlert(); alert.messageText=tr("Ключ OpenAI API", "OpenAI API key")
        alert.informativeText=tr("Ключ сохраняется на этом Mac в файле, доступном только вашей учётной записи, без запросов пароля. Вставьте ключ проекта OpenAI. Пустое поле удалит сохранённый ключ.","The key is stored only in this Mac’s APIKeyStore. Paste your OpenAI project key. An empty field removes the saved key.")
        let field=NSSecureTextField(frame:NSRect(x:0,y:0,width:380,height:26)); field.placeholderString="sk-…"; alert.accessoryView=field
        alert.addButton(withTitle:tr("Сохранить", "Save")); alert.addButton(withTitle:tr("Отмена", "Cancel"))
        alert.beginSheetModal(for:window) { [weak self] result in
            guard let self, result == .alertFirstButtonReturn else { return }
            let key=field.stringValue.trimmingCharacters(in:.whitespacesAndNewlines); field.stringValue=""
            do {
                if key.isEmpty { try APIKeyStore.remove(); self.status=self.tr("Ключ удалён", "Key removed") }
                else { guard key.hasPrefix("sk-"), !key.contains(where:{$0.isWhitespace}) else { throw failure("Проверьте формат API-ключа.","Check the API key format.") }; try APIKeyStore.save(key); self.status=self.tr("Ключ сохранён", "Key saved") }
                self.emit();Task { await self.refreshModels() }
            } catch { self.show(error) }
        }
        window.makeFirstResponder(field)
    }
    func refreshModels() async {
        guard let key=APIKeyStore.read(),!key.isEmpty else{return}
        do { let available=try await Cloud.models(key:key)
            if !available.isEmpty {models=available;UserDefaults.standard.set(available,forKey:"models");if !available.contains(model){model=available[0];UserDefaults.standard.set(model,forKey:"model")};emit()}
        }catch{ /* Offline launch remains usable with the previously discovered models. */ }
    }
    func checkUpdates() async {
        do {availableUpdate=try await Updater.check();emit()}catch{ /* A failed update check never interrupts audio work. */ }
    }
    func installUpdate() {
        guard !busy,!updateBusy,recorder==nil,let release=availableUpdate else{return}
        updateBusy=true;updatePhase="download";updatePercent=0;emit()
        updateTask=Task {
            var prepared:UpdatePlan?
            defer {if !updateRestarting {updateBusy=false;updatePhase="";updateTask=nil;emit()}}
            do {
                let file=try await Updater.download(release){progress in Task{@MainActor in
                    guard self.updatePhase=="download" else{return}
                    self.updatePercent=Int(progress*100);self.emit()
                }}
                defer{try? FileManager.default.removeItem(at:file)}
                try Task.checkCancellation()
                updatePhase="install";status=tr("Подготавливаю обновление…","Preparing update…");closePlayer();emit()
                let plan=try await Updater.prepare(file,release:release,target:Bundle.main.bundleURL,language:ui);prepared=plan
                try Task.checkCancellation()
                try await Updater.handoff(plan)
                updateRestarting=true;status=tr("Устанавливаем…","Installing…");emit()
                try? await Task.sleep(nanoseconds:250_000_000)
                NSApp.terminate(nil)
            }catch{
                if let prepared {try? FileManager.default.removeItem(at:prepared.root)}
                show(error)
            }
        }
    }
    func transcribe() {
        guard !busy, recorder == nil else { return }
        let batch: [Entry]
        if let entry=entries.first(where:{$0.id==selected}) {batch=[entry]}
        else {batch=entries.filter{$0.engine.isEmpty && $0.audioRemoved != true}}
        guard !batch.isEmpty else{return}
        let key=engine=="cloud" ? APIKeyStore.read() : nil
        if engine=="cloud" && (key ?? "").isEmpty { editKey(); return }
        if batch.count==1,!FileManager.default.isReadableFile(atPath:batch[0].path) {locateSource(batch[0].id);return}
        busy=true; closePlayer(); status=tr("Подготавливаю аудио…", "Preparing audio…"); emit()
        let chosenEngine=engine, chosenModel=model, chosenLanguage=language, chosenLocalModel=localModelName
        task=Task {
            defer { busy=false; task=nil; emit() }
            for entry in batch {
              if Task.isCancelled {break};selected=entry.id
              do {
                guard FileManager.default.isReadableFile(atPath:entry.path) else{throw failure("Файл недоступен: \(entry.name)","File unavailable: \(entry.name)")}
                let temp=FileManager.default.temporaryDirectory.appendingPathComponent("Govori-"+UUID().uuidString,isDirectory:true)
                try FileManager.default.createDirectory(at:temp,withIntermediateDirectories:true)
                defer { try? FileManager.default.removeItem(at:temp) }
                let parts=try await AudioConverter.convert(URL(fileURLWithPath:entry.path),into:temp)
                var localModel: URL?
                if chosenEngine=="local" {
                    status=tr("Проверяю модель Whisper \(chosenLocalModel); первая загрузка может занять несколько минут…", "Checking Whisper \(chosenLocalModel); the first download may take several minutes…"); emit()
                    localModel=try await LocalWhisper.model(name:chosenLocalModel) { progress in Task { @MainActor in self.status=self.tr("Загрузка модели: \(Int(progress*100))%", "Downloading model: \(Int(progress*100))%"); self.emit() } }
                }
                var texts:[String]=[]
                for (index,part) in parts.enumerated() {
                    try Task.checkCancellation()
                    status=tr("Распознаю часть \(index+1) из \(parts.count)…", "Transcribing part \(index+1) of \(parts.count)…"); emit()
                    if chosenEngine=="cloud" { texts.append(try await Cloud.transcribe(file:part,key:key!,model:chosenModel,language:chosenLanguage) { progress in
                        Task { @MainActor in
                            guard self.busy,self.task?.isCancelled==false else{return}
                            self.status=progress<1 ? self.tr("Отправляю часть \(index+1) из \(parts.count): \(Int(progress*100))%","Uploading part \(index+1) of \(parts.count): \(Int(progress*100))%") : self.tr("OpenAI обрабатывает часть \(index+1) из \(parts.count)…","OpenAI is processing part \(index+1) of \(parts.count)…")
                            self.emit()
                        }
                    }) }
                    else { let (text,log)=try await LocalWhisper.transcribe(file:part,model:localModel!,language:chosenLanguage)
                        texts.append(text)
                        if log.contains("Metal") || log.contains("METAL") { status="Whisper · Metal" }
                    }
                }
                try Task.checkCancellation()
                if let i=entries.firstIndex(where:{$0.id==entry.id}) {
                    entries[i].text=texts.filter{!$0.isEmpty}.joined(separator:"\n\n")
                    entries[i].engine=chosenEngine=="cloud" ? "OpenAI · \(chosenModel)" : "Whisper \(chosenLocalModel) · Metal"
                    let result=Transcript(text:entries[i].text,engine:entries[i].engine)
                    var versions=entry.versions; versions.insert(result,at:0); entries[i].transcripts=versions
                    try Store.save(entries)
                    status=entries[i].text.isEmpty ? tr("Речь не распознана", "No speech recognized") : tr("Расшифровка готова", "Transcript ready")
                }
              } catch {if Task.isCancelled {show(CancellationError());break};show(error);if error is CancellationError{break}}
            }
        }
    }
    func locateSource(_ id:String) {
        guard let index=entries.firstIndex(where:{$0.id==id}),entries[index].audioRemoved != true else{return}
        let panel=NSOpenPanel();panel.canChooseDirectories=false;panel.allowedContentTypes=[.audio,.movie,.data]
        panel.message=tr("Исходный файл перенесён. Укажите его новое расположение.","The source file moved. Locate it to keep its transcripts together.")
        panel.beginSheetModal(for:window) {[weak self] result in
            guard let self,result == .OK,let url=panel.url else{return}
            self.entries[index].path=url.path;self.persist();self.transcribe()
        }
    }
    func startRecording() async {
        guard recorder==nil && !busy else { return }
        let granted=await AVCaptureDevice.requestAccess(for:.audio)
        guard granted else { show(failure("Разрешите доступ к микрофону в Системных настройках → Конфиденциальность и безопасность → Микрофон.","Allow microphone access in System Settings → Privacy & Security → Microphone.")); return }
        guard recorder==nil && !busy else { return }
        do {
            closePlayer()
            let directory=try Store.directory("recordings")
            let url=directory.appendingPathComponent("REC-"+UUID().uuidString+".wav")
            let r=try MicrophoneRecorder(url:url,deviceUID:microphoneUID)
            r.errorHandler = { [weak self] error in Task { @MainActor in self?.stopRecording(); self?.show(error) } }
            guard r.record() else { throw failure("Не удалось начать запись. Проверьте микрофон в настройках звука.","Could not start recording. Check the microphone in Sound settings.") }
            let next=max(UserDefaults.standard.integer(forKey:"recordingNumber"),entries.filter{$0.owned}.count)+1
            UserDefaults.standard.set(next,forKey:"recordingNumber")
            let entry=Entry(path:url.path,name:String(format:"REC %02d",next),owned:true)
            entries.insert(entry,at:0);selected=entry.id;recordingID=entry.id
            recordingURL=url; recorder=r; paused=false;persist(); status=tr("Идёт запись с выбранного микрофона", "Recording from the selected microphone"); emit()
        } catch { show(error) }
    }
    func stopRecording() {
        guard let recorder, let url=recordingURL else { return }
        let duration=recorder.currentTime; recorder.stop(); self.recorder=nil; recordingURL=nil; paused=false
        let id=recordingID;recordingID=""
        if duration<0.2 {
            try? FileManager.default.removeItem(at:url);entries.removeAll{$0.id==id};selected=entries.last?.id ?? ""
            status=tr("Запишите хотя бы секунду звука", "Record at least one second of audio")
        } else { status=tr("Запись сохранена", "Recording saved") }
        persist();emit()
    }
    func play(_ id:String) {
        guard let entry=entries.first(where:{$0.id==id}) else { return }
        if playerID==id, let player {
            if player.rate != 0 { player.pause() } else { if player.currentTime().seconds >= (player.currentItem?.duration.seconds ?? .infinity)-0.1 { player.seek(to:.zero) }; player.play() }
        } else {
            guard FileManager.default.isReadableFile(atPath:entry.path) else { show(failure("Аудиофайл недоступен.","Audio file is unavailable.")); return }
            closePlayer(); playerID=id
            playbackTask=Task {
                do {
                    var url=URL(fileURLWithPath:entry.path)
                    if (try? await AVURLAsset(url:url).load(.isPlayable)) != true {
                        status=tr("Подготовка плеера…","Preparing playback…");emit()
                        let dir=FileManager.default.temporaryDirectory.appendingPathComponent("Govori-player-"+UUID().uuidString)
                        try FileManager.default.createDirectory(at:dir,withIntermediateDirectories:true)
                        playbackDirectory=dir
                        url=try await FFmpeg.playback(url,into:dir)
                    }
                    try Task.checkCancellation()
                    player=AVPlayer(url:url);player?.play()
                    playerEnd=NotificationCenter.default.addObserver(forName:.AVPlayerItemDidPlayToEndTime,object:player?.currentItem,queue:.main) { [weak self] _ in Task { @MainActor in self?.player?.pause();self?.emit() } }
                    playerFailure=NotificationCenter.default.addObserver(forName:.AVPlayerItemFailedToPlayToEndTime,object:player?.currentItem,queue:.main) { [weak self] _ in Task { @MainActor in self?.closePlayer();self?.show(failure("Не удалось воспроизвести файл.","Could not play this file.")) } }
                    status=tr("Готово","Ready");emit()
                } catch { if !(error is CancellationError) {closePlayer();show(error)} }
            }
        }
        emit()
    }
    func closePlayer() {
        playbackTask?.cancel();playbackTask=nil;player?.pause()
        for observer in [playerEnd,playerFailure].compactMap({$0}) {NotificationCenter.default.removeObserver(observer)}
        playerEnd=nil;playerFailure=nil;player=nil;playerID=""
        if let dir=playbackDirectory {try? FileManager.default.removeItem(at:dir)}
        playbackDirectory=nil
    }

    func remove(_ id:String) {
        guard !busy && recorder==nil, let entry=entries.first(where:{$0.id==id}) else { return }
        let alert=NSAlert(); alert.messageText=tr("Удалить «\(entry.name)»?","Remove “\(entry.name)”?")
        alert.informativeText=entry.owned ? tr("WAV с микрофона будет удалён. Расшифровки сохранятся.","The microphone WAV will be deleted. Transcripts are kept.") : tr("Исходный файл останется на диске. Расшифровки сохранятся.","The source file stays on disk. Transcripts are kept.")
        alert.addButton(withTitle:tr("Удалить","Remove")); alert.addButton(withTitle:tr("Отмена","Cancel"))
        alert.beginSheetModal(for:window) { [weak self] result in
            guard let self, result == .alertFirstButtonReturn else { return }
            do {
                if self.playerID==id { self.closePlayer() }
                if entry.owned { let root=try Store.directory("recordings").resolvingSymlinksInPath().path+"/"; let file=URL(fileURLWithPath:entry.path).resolvingSymlinksInPath(); if file.path.hasPrefix(root) && FileManager.default.fileExists(atPath:file.path) { try FileManager.default.removeItem(at:file) } }
                if entry.versions.isEmpty {self.entries.removeAll{$0.id==id}}
                else if let index=self.entries.firstIndex(where:{$0.id==id}) {self.entries[index].audioRemoved=true;self.entries[index].path=""}
                if self.selected==id { self.selected=self.entries.first?.id ?? "" }; self.persist(); self.emit()
            } catch { self.show(error) }
        }
    }
    func deleteTranscript(_ id:String,version:String) {
        guard !busy,let index=entries.firstIndex(where:{$0.id==id}) else{return}
        let alert=NSAlert();alert.messageText=tr("Удалить текст?","Delete transcript?");alert.informativeText=tr("Эта расшифровка будет удалена. Аудио останется.","This transcript will be deleted. The audio stays.")
        alert.addButton(withTitle:tr("Удалить","Delete"));alert.addButton(withTitle:tr("Отмена","Cancel"))
        alert.beginSheetModal(for:window) { [weak self] response in
            guard let self,response == .alertFirstButtonReturn else{return}
            var versions=self.entries[index].versions;versions.removeAll{$0.id==version}
            self.entries[index].transcripts=versions;self.entries[index].text=versions.first?.text ?? "";self.entries[index].engine=versions.first?.engine ?? ""
            if versions.isEmpty && self.entries[index].audioRemoved==true {self.entries.remove(at:index)}
            self.persist();self.emit();self.web.evaluateJavaScript("document.getElementById('transcriptDialog').close()")
        }
    }
    func export(_ id:String,version:String?=nil) {
        guard let entry=entries.first(where:{$0.id==id}) else { return }
        let panel=NSSavePanel(); panel.allowedContentTypes=[.plainText]; panel.nameFieldStringValue=URL(fileURLWithPath:entry.name).deletingPathExtension().lastPathComponent+".txt"
        panel.beginSheetModal(for:window) { [weak self] result in
            if result == .OK, let url=panel.url { do { try (entry.versions.first(where:{$0.id==version})?.text ?? entry.text).write(to:url,atomically:true,encoding:.utf8) } catch { self?.show(error) } }
        }
    }
    func applicationShouldTerminate(_ sender: NSApplication) -> NSApplication.TerminateReply {
        if selfTest { return .terminateNow }
        if updateBusy && !updateRestarting {updateTask?.cancel();return .terminateCancel}
        if recorder != nil { stopRecording() }
        if busy { task?.cancel() }
        closePlayer(); return .terminateNow
    }
    func windowShouldClose(_ sender:NSWindow)->Bool { !updateBusy }
    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool { !selfTest }
    func application(_ sender: NSApplication, openFiles filenames:[String]) { addFiles(filenames.map{URL(fileURLWithPath:$0)}); sender.reply(toOpenOrPrint:.success) }
}
