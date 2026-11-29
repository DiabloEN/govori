import AVFoundation
import CoreAudio
import AudioToolbox

struct MicrophoneDevice {
    var id: AudioDeviceID
    var uid: String
    var name: String
}
enum Microphones {
    static func available() -> [MicrophoneDevice] {
        var address=AudioObjectPropertyAddress(mSelector:kAudioHardwarePropertyDevices,mScope:kAudioObjectPropertyScopeGlobal,mElement:kAudioObjectPropertyElementMain)
        var size:UInt32=0
        guard AudioObjectGetPropertyDataSize(AudioObjectID(kAudioObjectSystemObject),&address,0,nil,&size)==noErr else{return []}
        var devices=[AudioDeviceID](repeating:0,count:Int(size)/MemoryLayout<AudioDeviceID>.size)
        guard AudioObjectGetPropertyData(AudioObjectID(kAudioObjectSystemObject),&address,0,nil,&size,&devices)==noErr else{return []}
        return devices.compactMap { id in
            var streams=AudioObjectPropertyAddress(mSelector:kAudioDevicePropertyStreams,mScope:kAudioDevicePropertyScopeInput,mElement:kAudioObjectPropertyElementMain)
            var streamSize:UInt32=0
            guard AudioObjectGetPropertyDataSize(id,&streams,0,nil,&streamSize)==noErr,streamSize>0 else{return nil}
            func string(_ selector:AudioObjectPropertySelector)->String {
                var a=AudioObjectPropertyAddress(mSelector:selector,mScope:kAudioObjectPropertyScopeGlobal,mElement:kAudioObjectPropertyElementMain)
                var value:Unmanaged<CFString>?;var bytes=UInt32(MemoryLayout<Unmanaged<CFString>?>.size)
                guard AudioObjectGetPropertyData(id,&a,0,nil,&bytes,&value)==noErr else{return ""}
                return value?.takeRetainedValue() as String? ?? ""
            }
            return MicrophoneDevice(id:id,uid:string(kAudioDevicePropertyDeviceUID),name:string(kAudioObjectPropertyName))
        }
    }
}

// Capture on the chosen hardware input without changing the system's default device.
final class MicrophoneRecorder: @unchecked Sendable {
    private let engine=AVAudioEngine()
    private let lock=NSLock()
    private var file:AVAudioFile?
    private var frames:AVAudioFramePosition=0
    private var sampleRate:Double=44100
    private var active=false
    private var stopped=false
    var errorHandler: (@Sendable (Error)->Void)?
    var currentTime:Double {lock.lock();defer{lock.unlock()};return Double(frames)/sampleRate}
    init(url:URL,deviceUID:String) throws {
        let input=engine.inputNode
        if !deviceUID.isEmpty {
            guard let device=Microphones.available().first(where:{$0.uid==deviceUID}), let unit=input.audioUnit else {throw failure("Выбранный микрофон недоступен. Выберите другой вход.","The selected microphone is unavailable. Choose another input.")}
            var id=device.id
            let code=AudioUnitSetProperty(unit,kAudioOutputUnitProperty_CurrentDevice,kAudioUnitScope_Global,0,&id,UInt32(MemoryLayout<AudioDeviceID>.size))
            guard code==noErr else {throw failure("Не удалось подключить выбранный микрофон (\(code)).","Could not connect to the selected microphone (\(code)).")}
        }
        let format=input.outputFormat(forBus:0)
        guard format.sampleRate>0,format.channelCount>0 else {throw failure("Микрофон не передаёт звук.","The microphone has no active audio format.")}
        sampleRate=format.sampleRate
        let settings:[String:Any]=[AVFormatIDKey:kAudioFormatLinearPCM,AVSampleRateKey:format.sampleRate,AVNumberOfChannelsKey:format.channelCount,AVLinearPCMBitDepthKey:16,AVLinearPCMIsFloatKey:false,AVLinearPCMIsBigEndianKey:false]
        file=try AVAudioFile(forWriting:url,settings:settings,commonFormat:format.commonFormat,interleaved:format.isInterleaved)
        input.installTap(onBus:0,bufferSize:4096,format:format){[weak self] buffer,_ in
            guard let self else{return};self.lock.lock()
            guard self.active,let file=self.file else{self.lock.unlock();return}
            do{try file.write(from:buffer);self.frames+=Int64(buffer.frameLength);self.lock.unlock()}
            catch{self.active=false;self.lock.unlock();self.errorHandler?(error)}
        }
        engine.prepare()
    }
    func record()->Bool {
        lock.lock();active=true;lock.unlock()
        if !engine.isRunning {do{try engine.start()}catch{lock.lock();active=false;lock.unlock();return false}}
        return true
    }
    func pause(){lock.lock();active=false;lock.unlock()}
    func stop(){
        guard !stopped else{return};stopped=true
        engine.stop();engine.inputNode.removeTap(onBus:0)
        lock.lock();active=false;file=nil;lock.unlock()
    }
    deinit{stop()}
}
