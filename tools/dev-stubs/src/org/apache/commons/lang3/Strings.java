package org.apache.commons.lang3;

/**
 * DEV STAND-IN ONLY. Newer versions of commons-lang3 (3.18+) have a "Strings"
 * helper that Forge uses in one place. Our workspace only has 3.14, so this
 * provides the two methods Forge needs. CS = case-sensitive.
 */
public final class Strings {
    public static final Strings CS = new Strings();
    private Strings() {}

    public boolean contains(CharSequence seq, CharSequence search) {
        return StringUtils.contains(seq, search);
    }

    public boolean containsAny(CharSequence seq, CharSequence... search) {
        return StringUtils.containsAny(seq, search);
    }
}
