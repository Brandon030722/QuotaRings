import AppKit
import WebKit

/// Each thermal sheet is one image and one physical page. WebKit's automatic
/// pagination can enter an endless loop with narrow roll-shaped documents.
@MainActor
final class ReceiptPrintView: NSView {
    private let sheets: [NSImage]
    private let paperWidth = 80.0 * 72.0 / 25.4

    init?(encoded: [String]) {
        guard !encoded.isEmpty, encoded.reduce(0, { $0 + $1.utf8.count }) < 96 * 1024 * 1024 else { return nil }
        let images = encoded.compactMap { value -> NSImage? in
            guard value.hasPrefix("iVBORw0KGgo"), let data = Data(base64Encoded: value),
                  let image = NSImage(data: data), image.size.width > 0, image.size.height > 0 else { return nil }
            return image
        }
        guard images.count == encoded.count else { return nil }
        sheets = images
        super.init(frame: NSRect(x: 0, y: 0, width: paperWidth, height: CGFloat(images.count) * 720))
    }
    required init?(coder: NSCoder) { nil }
    override var isFlipped: Bool { true }

    override func knowsPageRange(_ range: NSRangePointer) -> Bool {
        range.pointee = NSRange(location: 1, length: sheets.count)
        return true
    }
    override func rectForPage(_ page: Int) -> NSRect {
        guard sheets.indices.contains(page - 1) else { return .zero }
        let size = sheets[page - 1].size
        let info = NSPrintOperation.current?.printInfo ?? NSPrintInfo.shared
        let width = max(1, info.paperSize.width - info.leftMargin - info.rightMargin)
        let height = max(1, info.paperSize.height - info.topMargin - info.bottomMargin)
        let w = min(paperWidth, width, height * size.width / size.height)
        return NSRect(x: 0, y: CGFloat(page - 1) * 720, width: w, height: w * size.height / size.width)
    }
    override func draw(_ dirtyRect: NSRect) {
        let page = Int(dirtyRect.minY / 720) + 1
        guard sheets.indices.contains(page - 1) else { return }
        sheets[page - 1].draw(in: rectForPage(page), from: .zero, operation: .copy,
                             fraction: 1, respectFlipped: true, hints: nil)
    }
    func operation() -> NSPrintOperation {
        let info = NSPrintInfo.shared.copy() as! NSPrintInfo
        info.horizontalPagination = .clip
        info.verticalPagination = .clip
        info.isHorizontallyCentered = true
        info.isVerticallyCentered = false
        return NSPrintOperation(view: self, printInfo: info)
    }
}

/// A private, offline preview. Only a narrow, typed export bridge is exposed to the bundled page.
@MainActor
final class ReceiptWindow: NSObject, NSWindowDelegate, WKScriptMessageHandler, WKNavigationDelegate {
    private var window: NSWindow?
    private var web: WKWebView?
    private var filename = ""
    private let languageKey = "receiptLanguage"

    func show(snapshot: Data) throws {
        guard let url = Bundle.main.url(forResource: "Receipt", withExtension: "html") else {
            throw CocoaError(.fileNoSuchFile)
        }
        let template = try String(contentsOf: url, encoding: .utf8)
        let html = template.replacingOccurrences(of: "__QUOTA_RECEIPT_DATA__", with: snapshot.base64EncodedString())
        let panel: NSWindow
        if let existing = window, existing.attachedSheet != nil {
            existing.makeKeyAndOrderFront(nil)
            return
        } else if let existing = window {
            panel = existing
        } else {
            let visible = NSScreen.screens.first { $0.frame.contains(NSEvent.mouseLocation) }?.visibleFrame
                ?? NSScreen.main?.visibleFrame ?? CGRect(x: 0, y: 0, width: 900, height: 820)
            let size = CGSize(width: min(620, visible.width - 24), height: min(920, visible.height - 62))
            let frame = CGRect(x: visible.midX - size.width/2, y: visible.midY - size.height/2,
                               width: size.width, height: size.height)
            panel = NSWindow(contentRect: frame, styleMask: [.titled, .closable, .resizable, .miniaturizable],
                             backing: .buffered, defer: false)
            panel.contentMinSize = NSSize(width: 410, height: 470)
            panel.delegate = self
            panel.appearance = NSAppearance(named: .darkAqua)
            panel.backgroundColor = NSColor(white: 0.12, alpha: 1)
            panel.isReleasedWhenClosed = false
            panel.isRestorable = false
            panel.tabbingMode = .disallowed
            window = panel
        }
        discardPreview()
        let config = WKWebViewConfiguration()
        config.websiteDataStore = .nonPersistent()
        let lang = UserDefaults.standard.string(forKey: languageKey) ?? "zh"
        let selected = ["zh","en","both"].contains(lang) ? lang : "zh"
        let initScript = WKUserScript(source: "window.receiptLanguage = '\(selected)'",
                                      injectionTime: .atDocumentStart, forMainFrameOnly: true)
        config.userContentController.addUserScript(initScript)
        config.userContentController.add(self, name: "receipt")
        let view = WKWebView(frame: panel.contentView?.bounds ?? .zero, configuration: config)
        view.navigationDelegate = self
        view.allowsMagnification = false
        view.autoresizingMask = [.width, .height]
        web = view
        panel.contentView = view
        panel.title = title(selected)
        let formatter = DateFormatter()
        formatter.locale = Locale(identifier: "en_US_POSIX")
        formatter.dateFormat = "yyyy-MM-dd"
        filename = "QuotaRings-" + formatter.string(from: Date())
        view.loadHTMLString(html, baseURL: nil)
        if panel.isMiniaturized { panel.deminiaturize(nil) }
        NSApp.activate(ignoringOtherApps: true)
        panel.makeKeyAndOrderFront(nil)
    }

    private func title(_ lang: String) -> String {
        switch lang {
        case "en": return "Daily AI Receipt"
        case "both": return "每日 AI 账单 · Daily AI Receipt"
        default: return "每日 AI 账单"
        }
    }

    func webView(_ webView: WKWebView, decidePolicyFor action: WKNavigationAction,
                 decisionHandler: @escaping @MainActor (WKNavigationActionPolicy) -> Void) {
        decisionHandler(action.request.url?.scheme == "about" && action.navigationType == .other ? .allow : .cancel)
    }

    func userContentController(_ controller: WKUserContentController, didReceive message: WKScriptMessage) {
        guard message.webView === web, message.frameInfo.isMainFrame, let window, web != nil,
              let body = message.body as? [String: Any], let action = body["action"] as? String else { return }
        switch action {
        case "language":
            guard let lang = body["value"] as? String, ["zh","en","both"].contains(lang) else { return }
            UserDefaults.standard.set(lang, forKey: languageKey)
            window.title = title(lang)
        case "print":
            guard window.attachedSheet == nil, let images = body["images"] as? [String],
                  let printView = ReceiptPrintView(encoded: images) else { return }
            let job = printView.operation()
            job.jobTitle = filename
            job.runModal(for: window, delegate: nil, didRun: nil, contextInfo: nil)
        case "save":
            guard window.attachedSheet == nil, let base64 = body["value"] as? String,
                  base64.utf8.count < 64 * 1024 * 1024, let bytes = Data(base64Encoded: base64),
                  bytes.starts(with: [137,80,78,71,13,10,26,10]) else { return }
            let save = NSSavePanel()
            save.allowedContentTypes = [.png]
            let page = Int(body["page"] as? String ?? "") ?? 0
            let suffix = page > 0 ? "-\(page)" : ""
            save.nameFieldStringValue = filename + suffix + (body["back"] as? String == "true" ? "-back" : "") + ".png"
            save.beginSheetModal(for: window) { response in
                guard response == .OK, let url = save.url else { return }
                do { try bytes.write(to: url, options: .atomic) }
                catch { NSAlert(error: error).runModal() }
            }
        default: break
        }
    }

    private func discardPreview() {
        web?.configuration.userContentController.removeScriptMessageHandler(forName: "receipt")
        web?.stopLoading()
        web?.navigationDelegate = nil
        web = nil
    }

    func windowWillClose(_ notification: Notification) {
        discardPreview()
        window?.contentView = nil
        window = nil
    }
}
