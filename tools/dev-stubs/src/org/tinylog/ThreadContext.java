package org.tinylog;
/** DEV STAND-IN ONLY (tinylog per-thread logging context). */
public final class ThreadContext {
    private static final ThreadLocal<java.util.Map<String, String>> CTX = ThreadLocal.withInitial(java.util.HashMap::new);
    public static void put(String key, Object value) { CTX.get().put(key, String.valueOf(value)); }
    public static String get(String key) { return CTX.get().get(key); }
    public static void remove(String key) { CTX.get().remove(key); }
    public static void clear() { CTX.get().clear(); }
}
