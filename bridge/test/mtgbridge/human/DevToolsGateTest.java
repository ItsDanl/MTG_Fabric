package mtgbridge.human;

/** Pure server-policy test. Does not start any server or execute a developer action. */
public final class DevToolsGateTest {
    private static void require(boolean condition, String name) {
        if (!condition) throw new AssertionError(name);
    }

    public static void main(String[] args) {
        require(DevTools.allowedInOfflineSession(true, false, true, false, false, 1),
                "implicit loopback single-screen developer table");
        require(!DevTools.allowedInOfflineSession(false, false, true, false, false, 1),
                "ordinary offline table without developer request");
        require(!DevTools.allowedInOfflineSession(true, true, false, true, false, 4),
                "networked Commander");
        require(!DevTools.allowedInOfflineSession(true, true, false, true, true, 4),
                "networked Campaign");
        require(!DevTools.allowedInOfflineSession(true, true, false, true, true, 1),
                "network-facing Campaign with just one human");
        require(!DevTools.allowedInOfflineSession(true, true, true, false, false, 1),
                "explicit loopback remains denied");
        require(!DevTools.allowedInOfflineSession(true, false, true, true, false, 1),
                "join code without an explicit listener remains denied");
        require(!DevTools.allowedInOfflineSession(true, false, true, false, true, 1),
                "seat claim without an explicit listener remains denied");

        // Five booleans: request, explicit bind, loopback, join code, seat claim.
        // Only request+loopback (1+4) with exactly one human may pass.
        for (int flags = 0; flags < 32; flags++) {
            for (int humans = -1; humans <= 6; humans++) {
                boolean actual = DevTools.allowedInOfflineSession((flags & 1) != 0,
                        (flags & 2) != 0, (flags & 4) != 0,
                        (flags & 8) != 0, (flags & 16) != 0, humans);
                require(actual == (flags == 5 && humans == 1),
                        "unexpected developer authorization for flags=" + flags + " humans=" + humans);
            }
        }
        System.out.println("PASS developer tools offline gate (264 synthetic checks)");
    }
}
