package org.tinylog;

/**
 * DEV STAND-IN ONLY (not the real tinylog library).
 * Prints warnings/errors to the console and ignores debug messages.
 */
public final class Logger {
    private Logger() {}
    public static TaggedLogger tag(String tag) { return new TaggedLogger(tag); }
    public static void debug(String message, Object... args) {}
    public static void debug(Object message) {}
    public static void debug(Throwable t, String message, Object... args) {}
    public static void info(String message, Object... args) { System.out.println("[info] " + message); }
    public static void warn(String message, Object... args) { System.err.println("[warn] " + message); }
    public static void warn(Throwable t, String message, Object... args) { System.err.println("[warn] " + message); }
    public static void error(String message, Object... args) { System.err.println("[error] " + message); }
    public static void error(Throwable t, String message, Object... args) { System.err.println("[error] " + message + " " + t); }
    public static void error(Throwable t) { System.err.println("[error] " + t); }
}
