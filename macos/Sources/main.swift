import AppKit
MainActor.assumeIsolated {
    let application = NSApplication.shared
    let delegate = AppDelegate()
    application.delegate = delegate
    application.setActivationPolicy(CommandLine.arguments.contains("--self-test") ? .prohibited : .regular)
    withExtendedLifetime(delegate) { application.run() }
}
