import CoreGraphics
import Foundation

enum DesktopFocus {
    // Only inspect window geometry and ownership. Titles and screen contents aren't needed.
    static func hasWindow(_ windows: [[String: Any]], on display: CGRect, excluding ownPID: pid_t,
                          onlyOwner: pid_t? = nil) -> Bool {
        windows.contains { window in
            guard window[kCGWindowLayer as String] as? Int == 0,
                  let owner = window[kCGWindowOwnerPID as String] as? pid_t,
                  owner != ownPID, onlyOwner == nil || owner == onlyOwner,
                  (window[kCGWindowAlpha as String] as? Double ?? 1) > 0,
                  let bounds = window[kCGWindowBounds as String] as? NSDictionary,
                  let frame = CGRect(dictionaryRepresentation: bounds) else { return false }
            // Ignore Stage Manager thumbnails, desktop tools and narrow strips on adjoining displays.
            let visible = frame.intersection(display)
            return visible.width >= 160 && visible.height >= 64
        }
    }
}
