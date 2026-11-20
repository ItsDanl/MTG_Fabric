package org.tinylog;

/** DEV STAND-IN ONLY. See Logger.java. */
public class TaggedLogger {
    private final String tag;
    public TaggedLogger(String tag) { this.tag = tag; }
    public void debug(String message, Object... args) {}
    public void debug(Object message) {}
    public void trace(String message, Object... args) {}
    public void info(String message, Object... args) { if (!"NETWORK".equals(tag)) System.out.println("[" + tag + "] " + message); }
    public void info(Object message) { System.out.println("[" + tag + "] " + message); }
    public void warn(String message, Object... args) { System.err.println("[" + tag + " warn] " + message); }
    public void warn(Throwable t, String message, Object... args) { System.err.println("[" + tag + " warn] " + message); }
    public void error(String message, Object... args) { System.err.println("[" + tag + " error] " + message); }
    public void error(Throwable t, String message, Object... args) { System.err.println("[" + tag + " error] " + message + " " + t); }
    public void error(Throwable t) { System.err.println("[" + tag + " error] " + t); }
}
