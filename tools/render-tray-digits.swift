// Run on macOS: swift tools/render-tray-digits.swift assets/tray-digits.bin
import CoreGraphics
import CoreText
import Foundation

let size = 16
let font = CTFontCreateWithName("Arial-BoldMT" as CFString, 24, nil)
var atlas = Data()

for label in (0...100).map(String.init) + ["–"] {
    let characters = Array(label.utf16)
    var glyphs = [CGGlyph](repeating: 0, count: characters.count)
    precondition(CTFontGetGlyphsForCharacters(font, characters, &glyphs, glyphs.count))

    // Keep the natural shapes and spacing from the font before sizing the whole label.
    var advances = [CGSize](repeating: .zero, count: glyphs.count)
    CTFontGetAdvancesForGlyphs(font, .horizontal, glyphs, &advances, glyphs.count)
    let path = CGMutablePath()
    var position: CGFloat = 0
    for (glyph, advance) in zip(glyphs, advances) {
        if let outline = CTFontCreatePathForGlyph(font, glyph, nil) {
            path.addPath(outline, transform: CGAffineTransform(translationX: position, y: 0))
        }
        position += advance.width
    }

    let bounds = path.boundingBoxOfPath
    let scaleY: CGFloat = 0.70
    let scaleX = min(scaleY, 15.0 / bounds.width)
    let transform = CGAffineTransform(a: scaleX, b: 0, c: 0, d: scaleY,
        tx: (CGFloat(size) - bounds.width * scaleX) / 2 - bounds.minX * scaleX,
        ty: (CGFloat(size) - bounds.height * scaleY) / 2 - bounds.minY * scaleY)

    let bitmap = CGContext(data: nil, width: size, height: size, bitsPerComponent: 8,
        bytesPerRow: size, space: CGColorSpaceCreateDeviceGray(),
        bitmapInfo: CGImageAlphaInfo.none.rawValue)!
    bitmap.setFillColor(gray: 0, alpha: 1)
    bitmap.fill(CGRect(x: 0, y: 0, width: size, height: size))
    bitmap.setShouldAntialias(true)
    bitmap.setFillColor(gray: 1, alpha: 1)
    bitmap.concatenate(transform)
    bitmap.addPath(path)
    bitmap.fillPath()
    atlas.append(Data(bytes: bitmap.data!, count: size * size))
}

try atlas.write(to: URL(fileURLWithPath: CommandLine.arguments[1]))
