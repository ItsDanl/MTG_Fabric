package io.sentry;

/**
 * DEV STAND-IN ONLY (not the real Sentry library).
 * Forge uses Sentry to send crash reports. Our build workspace can't download
 * the real library, so this empty version lets Forge compile. It does nothing.
 * On a normal PC, Maven downloads the real one and this file isn't used.
 */
public final class Sentry {
    private Sentry() {}
    public static void addBreadcrumb(Breadcrumb b) {}
    public static void addBreadcrumb(String message) {}
    public static void setExtra(String key, String value) {}
    public static void removeExtra(String key) {}
    public static void captureException(Throwable t) { System.err.println("[forge-error] " + t); }
    public static void captureMessage(String message) {
        System.err.println("[forge-warning] " + message);
    }
}
