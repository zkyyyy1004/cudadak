// 쿠다닥 for macOS — same sounds/ folder as the Windows version.
import AppKit
import SwiftUI
import AVFoundation
import ServiceManagement

let order = ["cream", "seasalt", "alpaca", "holypanda", "topre", "turquoise", "blackink", "redink",
             "mxbrown", "mxred", "mxblack", "mxblue", "boxnavy", "bluealps", "buckling",
             "animal", "pon", "marimba", "musicbox", "bubble", "water",
             "wood", "wood-deep", "real", "tak", "toktok", "switch", "toggle", "tick",
             "basic", "soft", "crisp", "pop", "bbok", "drop", "glass", "pluck"]
let kor: [String: String] = [
    "cream": "크림 (크리미)", "seasalt": "바다소금", "alpaca": "알파카", "holypanda": "홀리판다 (도각)",
    "topre": "토프레 (무접점)", "turquoise": "터콰이즈", "blackink": "블랙잉크", "redink": "레드잉크",
    "mxbrown": "갈축", "mxblack": "흑축", "mxblue": "청축 (찰칵)", "boxnavy": "박스 네이비 (찰칵 묵직)",
    "bluealps": "청알프스", "buckling": "버클링 (옛날 IBM)",
    "animal": "동물 친구 말소리", "pon": "퐁퐁", "marimba": "마림바", "musicbox": "오르골",
    "bubble": "버블", "water": "물방울",
    "wood": "나무", "wood-deep": "나무 (묵직)", "real": "진짜 마우스", "tak": "탁", "toktok": "톡톡",
    "switch": "스위치", "toggle": "토글", "tick": "째깍", "basic": "기본 딸깍", "soft": "소프트 톡",
    "crisp": "또각", "pop": "뽁", "bbok": "뽀옥", "drop": "물방울 톡", "glass": "유리 땡", "pluck": "퉁"]

struct Pack {
    let id: String
    var name: String { kor[id] ?? id }
    var clips: [String: AVAudioPCMBuffer] = [:]
    var keys: [String] = []

    static func loadAll(_ dir: URL, needKeys: Bool) -> [Pack] {
        let fm = FileManager.default
        guard let subs = try? fm.contentsOfDirectory(at: dir, includingPropertiesForKeys: nil) else { return [] }
        var packs: [Pack] = []
        for d in subs where d.hasDirectoryPath && d.lastPathComponent != "mouse" {
            var p = Pack(id: d.lastPathComponent)
            let files = ((try? fm.contentsOfDirectory(at: d, includingPropertiesForKeys: nil)) ?? [])
                .filter { $0.pathExtension.lowercased() == "wav" }
                .sorted { $0.lastPathComponent < $1.lastPathComponent }
            for f in files {
                guard let buf = load(f) else { continue }
                let n = f.deletingPathExtension().lastPathComponent.lowercased()
                p.clips[n] = buf
                if !n.hasSuffix("_up") && !["space", "enter", "backspace", "down", "up"].contains(n) { p.keys.append(n) }
            }
            if needKeys ? !p.keys.isEmpty : p.clips["down"] != nil { packs.append(p) }
        }
        return packs.sorted { (order.firstIndex(of: $0.id) ?? 99, $0.id) < (order.firstIndex(of: $1.id) ?? 99, $1.id) }
    }

    static func load(_ url: URL) -> AVAudioPCMBuffer? {
        guard let f = try? AVAudioFile(forReading: url),
              let b = AVAudioPCMBuffer(pcmFormat: f.processingFormat, frameCapacity: AVAudioFrameCount(f.length)),
              (try? f.read(into: b)) != nil else { return nil }
        return b
    }
}

// pool of player nodes so fast typing overlaps instead of cutting off
final class Player {
    let engine = AVAudioEngine()
    var nodes: [AVAudioPlayerNode] = []
    var next = 0
    let format = AVAudioFormat(standardFormatWithSampleRate: 44100, channels: 1)!

    init() {
        for _ in 0..<10 {
            let n = AVAudioPlayerNode()
            engine.attach(n)
            engine.connect(n, to: engine.mainMixerNode, format: format)
            nodes.append(n)
        }
        try? engine.start()
    }

    func play(_ b: AVAudioPCMBuffer?, _ vol: Double) {
        guard let b = b, vol > 0, b.format == format else { return } // shortcut: only 44.1kHz mono wav plays, convert others first
        if !engine.isRunning { try? engine.start() }
        let n = nodes[next]; next = (next + 1) % nodes.count
        n.stop()
        n.volume = Float(vol)
        n.scheduleBuffer(b, at: nil)
        n.play()
    }
}

final class AppState: ObservableObject {
    let d = UserDefaults.standard
    let player = Player()
    let packs: [Pack]
    let mice: [Pack]
    var held: [UInt16: String] = [:]

    @Published var keyOn: Bool { didSet { d.set(keyOn, forKey: "key") } }
    @Published var mouseOn: Bool { didSet { d.set(mouseOn, forKey: "mouse") } }
    @Published var kvol: Double { didSet { d.set(kvol, forKey: "kvol") } }
    @Published var mvol: Double { didSet { d.set(mvol, forKey: "mvol") } }
    @Published var packIdx: Int { didSet { d.set(packs.isEmpty ? "" : packs[packIdx].id, forKey: "pack") } }
    @Published var mouseIdx: Int { didSet { d.set(mice.isEmpty ? "" : mice[mouseIdx].id, forKey: "mousepack") } }
    @Published var trusted = AXIsProcessTrusted()
    @Published var autostart = SMAppService.mainApp.status == .enabled

    init() {
        let sd = Bundle.main.resourceURL!.appendingPathComponent("sounds")
        packs = Pack.loadAll(sd, needKeys: true)
        mice = Pack.loadAll(sd.appendingPathComponent("mouse"), needKeys: false)
        d.register(defaults: ["key": true, "mouse": true, "kvol": 0.6, "mvol": 0.6, "pack": "mxbrown", "mousepack": "soft"])
        keyOn = d.bool(forKey: "key"); mouseOn = d.bool(forKey: "mouse")
        kvol = d.double(forKey: "kvol"); mvol = d.double(forKey: "mvol")
        let pn = d.string(forKey: "pack"), mn = d.string(forKey: "mousepack")
        packIdx = packs.firstIndex { $0.id == pn } ?? 0
        mouseIdx = mice.firstIndex { $0.id == mn } ?? 0
    }

    var packName: String { packs.isEmpty ? "(소리 없음)" : packs[packIdx].name }
    var mouseName: String { mice.isEmpty ? "(소리 없음)" : mice[mouseIdx].name }

    func stepKey(_ s: Int) { guard !packs.isEmpty else { return }; packIdx = (packIdx + s + packs.count) % packs.count; previewKey() }
    func stepMouse(_ s: Int) { guard !mice.isEmpty else { return }; mouseIdx = (mouseIdx + s + mice.count) % mice.count; previewMouse() }
    func previewKey() { let p = packs[packIdx]; player.play(p.clips[p.keys[0]], kvol) }
    func previewMouse() { player.play(mice[mouseIdx].clips["down"], mvol) }

    func key(_ e: NSEvent) {
        guard keyOn, !packs.isEmpty else { return }
        let p = packs[packIdx]
        if e.type == .keyUp {
            guard let n = held.removeValue(forKey: e.keyCode) else { return }
            player.play(p.clips[n + "_up"] ?? p.clips["key_up"], kvol)
            return
        }
        if e.isARepeat || held[e.keyCode] != nil { return } // ignore auto-repeat while held
        var n: String? = [49: "space", 36: "enter", 76: "enter", 51: "backspace"][e.keyCode]
        if n == nil || p.clips[n!] == nil { n = p.keys.randomElement() }
        guard let name = n else { return }
        held[e.keyCode] = name
        player.play(p.clips[name], kvol)
    }

    // modifier keys (shift, cmd…) arrive as flagsChanged, not keyDown
    func flags(_ e: NSEvent) {
        guard keyOn, !packs.isEmpty else { return }
        let p = packs[packIdx]
        if held[e.keyCode] != nil {
            let n = held.removeValue(forKey: e.keyCode)!
            player.play(p.clips[n + "_up"] ?? p.clips["key_up"], kvol)
        } else if let n = p.keys.randomElement() {
            held[e.keyCode] = n
            player.play(p.clips[n], kvol)
        }
    }

    func mouse(_ down: Bool) {
        guard mouseOn, !mice.isEmpty else { return }
        player.play(mice[mouseIdx].clips[down ? "down" : "up"], mvol)
    }

    func setAutostart(_ on: Bool) {
        do { if on { try SMAppService.mainApp.register() } else { try SMAppService.mainApp.unregister() } } catch {}
        autostart = SMAppService.mainApp.status == .enabled
    }
}

let BG = Color(red: 1, green: 248 / 255, blue: 240 / 255)
let LINE = Color(red: 240 / 255, green: 226 / 255, blue: 208 / 255)
let MINT = Color(red: 46 / 255, green: 196 / 255, blue: 166 / 255)
let INK = Color(red: 60 / 255, green: 52 / 255, blue: 48 / 255)
let SUB = Color(red: 150 / 255, green: 136 / 255, blue: 126 / 255)

struct Keycap<L: View>: View {
    let label: L
    var body: some View {
        label.foregroundColor(INK).padding(.horizontal, 10).frame(height: 28)
            .background(RoundedRectangle(cornerRadius: 8).fill(BG))
            .overlay(RoundedRectangle(cornerRadius: 8).stroke(LINE))
    }
}

struct SoundCard: View {
    let title: String
    @Binding var on: Bool
    let name: String
    let names: [String]
    let step: (Int) -> Void
    let pick: (Int) -> Void
    @Binding var vol: Double

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            HStack {
                Text(title).font(.system(size: 14, weight: .bold)).foregroundColor(INK)
                Spacer()
                Toggle("", isOn: $on).toggleStyle(.switch).labelsHidden()
            }
            HStack(spacing: 6) {
                Button { step(-1) } label: { Keycap(label: Text("◀")) }.buttonStyle(.plain)
                Menu {
                    ForEach(names.indices, id: \.self) { i in Button(names[i]) { pick(i) } }
                } label: {
                    Keycap(label: HStack { Text(name).lineLimit(1); Spacer(); Text("▾").foregroundColor(SUB) })
                }.menuStyle(.borderlessButton).menuIndicator(.hidden)
                Button { step(1) } label: { Keycap(label: Text("▶")) }.buttonStyle(.plain)
            }
            HStack {
                Text("볼륨").font(.system(size: 12)).foregroundColor(SUB)
                Slider(value: $vol, in: 0...1)
            }
        }
        .padding(16)
        .background(RoundedRectangle(cornerRadius: 14).fill(Color.white))
        .overlay(RoundedRectangle(cornerRadius: 14).stroke(LINE))
    }
}

struct ContentView: View {
    @ObservedObject var s: AppState
    let chara = NSImage(contentsOf: Bundle.main.url(forResource: "chara", withExtension: "png")!)

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            HStack(alignment: .top) {
                VStack(alignment: .leading, spacing: 2) {
                    Text("쿠다닥").font(.system(size: 26, weight: .heavy)).foregroundColor(INK)
                    Text("키보드 · 마우스 효과음").font(.system(size: 12)).foregroundColor(SUB)
                }
                Spacer()
                if let c = chara { Image(nsImage: c).resizable().scaledToFit().frame(width: 72, height: 72) }
            }
            if !s.trusted {
                VStack(alignment: .leading, spacing: 6) {
                    Text("키보드 소리를 내려면 '손쉬운 사용' 권한이 필요해요").font(.system(size: 12, weight: .bold))
                    Button("설정 열기") {
                        NSWorkspace.shared.open(URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility")!)
                    }
                }
                .foregroundColor(INK).padding(12).frame(maxWidth: .infinity, alignment: .leading)
                .background(RoundedRectangle(cornerRadius: 12).fill(Color(red: 1, green: 0.93, blue: 0.85)))
            }
            SoundCard(title: "⌨  키보드", on: $s.keyOn, name: s.packName, names: s.packs.map { $0.name },
                      step: s.stepKey, pick: { s.packIdx = $0; s.previewKey() }, vol: $s.kvol)
            SoundCard(title: "🖱  마우스", on: $s.mouseOn, name: s.mouseName, names: s.mice.map { $0.name },
                      step: s.stepMouse, pick: { s.mouseIdx = $0; s.previewMouse() }, vol: $s.mvol)
            HStack {
                Text("Mac 켜면 자동 실행").font(.system(size: 12)).foregroundColor(SUB)
                Spacer()
                Toggle("", isOn: Binding(get: { s.autostart }, set: { s.setAutostart($0) })).toggleStyle(.switch).labelsHidden()
            }
            .padding(14)
            .background(RoundedRectangle(cornerRadius: 14).fill(Color.white))
            .overlay(RoundedRectangle(cornerRadius: 14).stroke(LINE))
        }
        .padding(16)
        .frame(width: 300)
        .background(BG)
        .tint(MINT)
    }
}

final class AppDelegate: NSObject, NSApplicationDelegate {
    let state = AppState()
    var window: NSWindow!
    var status: NSStatusItem!
    var monitors: [Any] = []

    func applicationDidFinishLaunching(_ n: Notification) {
        window = NSWindow(contentRect: .zero, styleMask: [.titled, .closable, .miniaturizable], backing: .buffered, defer: false)
        window.title = "쿠다닥"
        window.isReleasedWhenClosed = false
        window.contentView = NSHostingView(rootView: ContentView(s: state))
        window.setContentSize(window.contentView!.fittingSize)
        window.center()
        window.makeKeyAndOrderFront(nil)
        NSApp.activate(ignoringOtherApps: true)

        status = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        if let img = NSImage(contentsOf: Bundle.main.url(forResource: "chara", withExtension: "png")!) {
            img.size = NSSize(width: 18, height: 18); status.button?.image = img
        }
        let menu = NSMenu()
        menu.addItem(NSMenuItem(title: "창 열기", action: #selector(showWin), keyEquivalent: ""))
        menu.addItem(.separator())
        menu.addItem(NSMenuItem(title: "종료", action: #selector(NSApplication.terminate(_:)), keyEquivalent: "q"))
        status.menu = menu

        // asks macOS for the Accessibility permission (needed to hear keys typed in other apps)
        let opt = [kAXTrustedCheckOptionPrompt.takeUnretainedValue() as String: true] as CFDictionary
        state.trusted = AXIsProcessTrustedWithOptions(opt)
        installMonitors()
        // global key monitors only start working after the permission is granted, so re-install then
        Timer.scheduledTimer(withTimeInterval: 2, repeats: true) { [weak self] _ in
            guard let self = self else { return }
            let t = AXIsProcessTrusted()
            if t != self.state.trusted { self.state.trusted = t; if t { self.installMonitors() } }
        }
    }

    func installMonitors() {
        monitors.forEach { NSEvent.removeMonitor($0) }
        monitors = []
        let s = state
        let keys: NSEvent.EventTypeMask = [.keyDown, .keyUp]
        let downs: NSEvent.EventTypeMask = [.leftMouseDown, .rightMouseDown, .otherMouseDown]
        let ups: NSEvent.EventTypeMask = [.leftMouseUp, .rightMouseUp, .otherMouseUp]
        if let m = NSEvent.addGlobalMonitorForEvents(matching: keys, handler: { s.key($0) }) { monitors.append(m) }
        if let m = NSEvent.addGlobalMonitorForEvents(matching: .flagsChanged, handler: { s.flags($0) }) { monitors.append(m) }
        if let m = NSEvent.addGlobalMonitorForEvents(matching: downs, handler: { _ in s.mouse(true) }) { monitors.append(m) }
        if let m = NSEvent.addGlobalMonitorForEvents(matching: ups, handler: { _ in s.mouse(false) }) { monitors.append(m) }
        // global monitors skip events sent to this app's own window
        if let m = NSEvent.addLocalMonitorForEvents(matching: keys, handler: { s.key($0); return $0 }) { monitors.append(m) }
        if let m = NSEvent.addLocalMonitorForEvents(matching: .flagsChanged, handler: { s.flags($0); return $0 }) { monitors.append(m) }
        if let m = NSEvent.addLocalMonitorForEvents(matching: downs, handler: { e in s.mouse(true); return e }) { monitors.append(m) }
        if let m = NSEvent.addLocalMonitorForEvents(matching: ups, handler: { e in s.mouse(false); return e }) { monitors.append(m) }
    }

    @objc func showWin() { window.makeKeyAndOrderFront(nil); NSApp.activate(ignoringOtherApps: true) }
    func applicationShouldTerminateAfterLastWindowClosed(_ s: NSApplication) -> Bool { false }
    func applicationShouldHandleReopen(_ s: NSApplication, hasVisibleWindows: Bool) -> Bool { showWin(); return true }
}

@main
struct Main {
    static let delegate = AppDelegate()
    static func main() {
        let app = NSApplication.shared
        app.delegate = delegate
        app.run()
    }
}
