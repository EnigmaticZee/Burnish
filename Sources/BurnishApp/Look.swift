import AppKit
import SwiftUI

/// Burnish's look: warm white or warm black windows, one amber for things you press, one grey for
/// the picked app, and pill-shaped controls. Every view takes its colours and controls from here.
enum Look {
    static let window = Color(light: 0xFFFFFF, dark: 0x1B1815)
    static let sheet = Color(light: 0xFFFFFF, dark: 0x2A2622)
    static let ink = Color(light: 0x20160A, dark: 0xF8F3EA)
    /// Secondary text. At least 4.6:1 on every background here.
    static let quiet = Color(light: 0x6B6053, dark: 0xB3A898)
    static let pill = Color(light: 0xF3F0EA, dark: 0x29241F)
    static let pickedTab = Color(light: 0xFFFFFF, dark: 0x443B32)
    static let pickedRow = Color(light: 0xE9E5DE, dark: 0x3A3632)
    static let chip = Color(light: 0x20160A, dark: 0xF8F3EA, lightAlpha: 0.08, darkAlpha: 0.13)
    /// Behind screens that have no app to take a colour from.
    static let neutral = Color(light: 0xF7F6F4, dark: 0x242220)
    static let hair = Color(light: 0x20160A, dark: 0xF8F3EA, lightAlpha: 0.12, darkAlpha: 0.14)
    /// Cards inside the app's box.
    static let card = Color(light: 0xFFFFFF, dark: 0xF8F3EA, darkAlpha: 0.055)

    static let bar = Color(light: 0x20160A, dark: 0xF8F3EA)
    static let barInk = Color(light: 0xFFFFFF, dark: 0x20160A)
    static let barQuiet = Color(light: 0xCDC2B2, dark: 0x6B6053)
    static let barTrack = Color(light: 0xFFFFFF, dark: 0x20160A, lightAlpha: 0.2, darkAlpha: 0.16)

    static let amber = Color(light: 0xF2AE43, dark: 0xF2AE43)
    /// Text and marks on amber, in both themes.
    static let onAmber = Color(light: 0x20160A, dark: 0x20160A)
    /// Seals and small symbols.
    static let mark = Color(light: 0x8F5312, dark: 0xF2AE43)
    static let onMark = Color(light: 0xFFFFFF, dark: 0x20160A)
    /// Empty ticks and switches that are off: 3:1 or better against the window and the picked row.
    static let ring = Color(light: 0x857A6C, dark: 0x9A8F80)

    static func font(_ size: CGFloat, _ weight: Font.Weight = .regular) -> Font { .system(size: size, weight: weight) }
}

extension Color {
    init(light: UInt32, dark: UInt32, lightAlpha: CGFloat = 1, darkAlpha: CGFloat = 1) {
        self.init(nsColor: NSColor(name: nil) { appearance in
            let isDark = appearance.bestMatch(from: [.darkAqua, .aqua]) == .darkAqua
            let hex = isDark ? dark : light
            return NSColor(srgbRed: CGFloat((hex >> 16) & 0xFF) / 255, green: CGFloat((hex >> 8) & 0xFF) / 255,
                           blue: CGFloat(hex & 0xFF) / 255, alpha: isDark ? darkAlpha : lightAlpha)
        })
    }
}

// MARK: Buttons

/// The kinds of button: `main` for the one big action, `soft` for one app's action, `plain` for
/// everything else, and `quiet` for the lesser half of a pair.
struct PillButton: ButtonStyle {
    enum Kind { case main, soft, plain, quiet }
    var kind: Kind = .plain
    var height: CGFloat = 36

    func makeBody(configuration: Configuration) -> some View {
        Face(configuration: configuration, kind: kind, height: height)
    }

    private struct Face: View {
        let configuration: Configuration
        let kind: Kind
        let height: CGFloat
        @Environment(\.isEnabled) private var isEnabled
        @State private var hovering = false

        var body: some View {
            configuration.label
                .font(Look.font(height >= 41 ? 14 : height >= 36 ? 13 : 12, kind == .main ? .bold : .semibold))
                .lineLimit(1)
                .foregroundStyle(!isEnabled ? Look.quiet : kind == .main ? Look.onAmber : Look.ink)
                .padding(.horizontal, height >= 41 ? 21 : height >= 36 ? 16 : 13)
                .frame(height: height)
                .background(Capsule().fill(fill))
                .overlay { if kind == .plain, isEnabled { Capsule().strokeBorder(Look.hair) } }
                .contentShape(Capsule())
                .contentShape(.focusEffect, Capsule())
                .onHover { hovering = $0 }
        }

        private var fill: Color {
            guard isEnabled else { return Look.pill }
            let step = configuration.isPressed ? 2 : hovering ? 1 : 0
            return switch kind {
            case .main: [Look.amber, Color(light: 0xF6BE66, dark: 0xF6BE66), Color(light: 0xDE9A2E, dark: 0xDE9A2E)][step]
            case .soft: [Color(light: 0xFBE8C6, dark: 0x48361C), Color(light: 0xF7DDAF, dark: 0x5A4424), Color(light: 0xEFCF97, dark: 0x3A2B15)][step]
            case .quiet: [Look.pill, Look.pickedRow, Look.pickedRow][step]
            case .plain: [Color(light: 0xFFFFFF, dark: 0x3A332C), Color(light: 0xF6F3EE, dark: 0x463E36), Color(light: 0xEAE5DC, dark: 0x2E2822)][step]
            }
        }
    }
}

/// A round button holding one symbol: 28 points in the title bar, 36 beside an app's buttons.
struct RoundButton: ButtonStyle {
    var size: CGFloat = 28
    var outlined = false

    func makeBody(configuration: Configuration) -> some View {
        Face(configuration: configuration, size: size, outlined: outlined)
    }

    private struct Face: View {
        let configuration: Configuration
        let size: CGFloat
        let outlined: Bool
        @Environment(\.isEnabled) private var isEnabled
        @State private var hovering = false

        var body: some View {
            configuration.label
                .labelStyle(.iconOnly)
                .font(Look.font(size >= 36 ? 14 : 12, .semibold))
                .foregroundStyle(isEnabled ? Look.ink : Look.quiet)
                .frame(width: size, height: size)
                .background(Circle().fill(outlined ? Color(light: 0xFFFFFF, dark: 0x3A332C) : Look.pill))
                .overlay { Circle().fill(Look.chip).opacity(configuration.isPressed ? 1 : hovering && isEnabled ? 0.6 : 0) }
                .overlay { if outlined { Circle().strokeBorder(Look.hair) } }
                .contentShape(Circle())
                .contentShape(.focusEffect, Circle())
                .onHover { hovering = $0 }
        }
    }
}

/// Underlined text that acts, like "Full release notes".
struct TextLink: ButtonStyle {
    var size: CGFloat = 12

    func makeBody(configuration: Configuration) -> some View {
        configuration.label
            .font(Look.font(size, .semibold))
            .underline()
            .foregroundStyle(Look.ink.opacity(configuration.isPressed ? 0.6 : 1))
            .contentShape(Rectangle())
    }
}

/// A row of choices in one pill: the lists in the main window, the tabs in Settings.
struct PillTabs<Tab: Hashable & Identifiable>: View {
    let tabs: [Tab]
    @Binding var selection: Tab
    let title: (Tab) -> String
    var count: (Tab) -> Int = { _ in 0 }

    var body: some View {
        HStack(spacing: 0) {
            ForEach(tabs) { tab in
                let picked = tab == selection
                Button { selection = tab } label: {
                    HStack(spacing: 5) {
                        Text(verbatim: title(tab)).fontWeight(.semibold).foregroundStyle(picked ? Look.ink : Look.quiet)
                        if count(tab) > 0 { Text(count(tab), format: .number).fontWeight(.medium).monospacedDigit().foregroundStyle(Look.quiet) }
                    }
                    .font(Look.font(13))
                    .lineLimit(1)
                    .fixedSize()
                    .padding(.horizontal, 11)
                    .frame(height: 26)
                    .background {
                        if picked { Capsule().fill(Look.pickedTab).shadow(color: Color(light: 0x281905, dark: 0, lightAlpha: 0.16, darkAlpha: 0), radius: 1.5, y: 1) }
                    }
                    .contentShape(Capsule())
                    .contentShape(.focusEffect, Capsule())
                }
                .buttonStyle(.plain)
                .accessibilityAddTraits(picked ? .isSelected : [])
            }
        }
        .padding(4)
        .background(Capsule().fill(Look.pill))
        .accessibilityElement(children: .contain)
    }
}

// MARK: Ticks, switches and drop-downs

/// The round tick beside an update.
struct TickStyle: ToggleStyle {
    func makeBody(configuration: Configuration) -> some View {
        Button { configuration.isOn.toggle() } label: {
            ZStack {
                if configuration.isOn {
                    Circle().fill(Look.amber)
                    Image(systemName: "checkmark").font(Look.font(9, .heavy)).foregroundStyle(Look.onAmber)
                } else {
                    Circle().strokeBorder(Look.ring, lineWidth: 2)
                }
            }
            .frame(width: 20, height: 20)
            .contentShape(Circle())
            .contentShape(.focusEffect, Circle())
        }
        .buttonStyle(.plain)
        .accessibilityRepresentation { Toggle(isOn: configuration.$isOn) { configuration.label } }
    }
}

/// Amber when on, a clearly visible grey when off.
struct SwitchStyle: ToggleStyle {
    @Environment(\.isEnabled) private var isEnabled

    func makeBody(configuration: Configuration) -> some View {
        Button {
            withAnimation(.easeOut(duration: 0.15)) { configuration.isOn.toggle() }
        } label: {
            Capsule().fill(configuration.isOn ? Look.amber : Look.ring)
                .frame(width: 31, height: 19)
                .overlay(alignment: configuration.isOn ? .trailing : .leading) {
                    Circle().fill(.white).frame(width: 16, height: 16).padding(2)
                }
                .opacity(isEnabled ? 1 : 0.45)
                .contentShape(Capsule())
                .contentShape(.focusEffect, Capsule())
        }
        .buttonStyle(.plain)
        .accessibilityRepresentation { Toggle(isOn: configuration.$isOn) { configuration.label } }
    }
}

/// A drop-down that looks like the other pills.
struct PillPicker<Value: Hashable>: View {
    let title: LocalizedStringKey
    let options: [Value]
    @Binding var selection: Value
    let label: (Value) -> String
    /// Words in front of the current choice, for a picker with no label beside it.
    var prefix: String?

    var body: some View {
        Menu {
            Picker(title, selection: $selection) {
                ForEach(options, id: \.self) { Text(verbatim: label($0)).tag($0) }
            }
            .pickerStyle(.inline)
            .labelsHidden()
        } label: {
            HStack(spacing: 7) {
                Text(verbatim: (prefix.map { $0 + ": " } ?? "") + label(selection))
                Image(systemName: "chevron.down").font(Look.font(9, .bold))
            }
        }
        .menuStyle(.button)
        .menuIndicator(.hidden)
        .buttonStyle(PillButton(height: 30))
        .fixedSize()
        .accessibilityLabel(Text(title))
        .accessibilityValue(Text(verbatim: label(selection)))
    }
}

// MARK: Surfaces

/// A card inside an app's box, for a question or something worth reading.
struct Card<Content: View>: View {
    var symbol: String?
    @ViewBuilder let content: Content

    var body: some View {
        HStack(alignment: .top, spacing: 11) {
            if let symbol { Image(systemName: symbol).font(Look.font(17)).foregroundStyle(Look.mark).frame(width: 21) }
            VStack(alignment: .leading, spacing: 0) { content }
            Spacer(minLength: 0)
        }
        .font(Look.font(13))
        .padding(.horizontal, 18)
        .padding(.vertical, 16)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(RoundedRectangle(cornerRadius: 15, style: .continuous).fill(Look.card))
        .overlay(RoundedRectangle(cornerRadius: 15, style: .continuous).strokeBorder(Look.hair))
    }
}

/// Small print.
struct Fine: View {
    let text: Text
    init(_ text: LocalizedStringKey) { self.text = Text(text) }
    init(verbatim: String) { text = Text(verbatim: verbatim) }

    var body: some View {
        text.font(Look.font(11)).foregroundStyle(Look.quiet).fixedSize(horizontal: false, vertical: true)
    }
}

/// A question or a short form over the window: a title, its content, and buttons at the bottom right.
struct SheetFrame<Content: View, Buttons: View>: View {
    let title: String
    var width: CGFloat = 426
    @ViewBuilder let content: Content
    @ViewBuilder let buttons: Buttons

    var body: some View {
        VStack(alignment: .leading, spacing: 10) {
            Text(verbatim: title).font(Look.font(17, .bold)).tracking(-0.3).fixedSize(horizontal: false, vertical: true)
                .accessibilityAddTraits(.isHeader)
            content
            HStack(spacing: 8) {
                Spacer(minLength: 0)
                buttons
            }
            .padding(.top, 8)
        }
        .font(Look.font(13))
        .foregroundStyle(Look.ink)
        .padding(.horizontal, 25)
        .padding(.top, 23)
        .padding(.bottom, 20)
        .frame(width: width)
        .background(Look.sheet)
    }
}

/// A text field in a rounded box, amber while you type in it.
struct FieldBox: ViewModifier {
    var height: CGFloat = 36
    @FocusState private var focused: Bool

    func body(content: Content) -> some View {
        content
            .textFieldStyle(.plain)
            .font(Look.font(13))
            .focused($focused)
            .padding(.horizontal, 11)
            .frame(height: height)
            .background(RoundedRectangle(cornerRadius: 11, style: .continuous).fill(Look.window))
            .overlay(RoundedRectangle(cornerRadius: 11, style: .continuous)
                .strokeBorder(focused ? Look.amber : Look.ring, lineWidth: focused ? 2 : 1))
    }
}

extension ToolbarContent {
    /// From macOS 26 the system puts its own glass behind toolbar items; Burnish's pills bring their own background.
    @ToolbarContentBuilder
    func withoutGlass() -> some ToolbarContent {
        if #available(macOS 26.0, *) { sharedBackgroundVisibility(.hidden) } else { self }
    }
}

/// Keeps the items after it at the window's right edge.
struct PushRight: ToolbarContent {
    var body: some ToolbarContent {
        if #available(macOS 26.0, *) {
            ToolbarSpacer(.flexible, placement: .primaryAction)
        } else {
            ToolbarItem(placement: .primaryAction) { Spacer() }
        }
    }
}

/// A Settings window ignores `windowToolbarStyle` and leaves its close button out of line with the
/// tabs, so this sets the style on the window itself.
struct UnifiedToolbar: NSViewRepresentable {
    final class Probe: NSView {
        override func viewDidMoveToWindow() {
            super.viewDidMoveToWindow()
            window?.toolbarStyle = .unified
        }
    }

    func makeNSView(context: Context) -> Probe { Probe() }
    func updateNSView(_ view: Probe, context: Context) { view.window?.toolbarStyle = .unified }
}
