package org.tinylog.writers;
import org.tinylog.core.LogEntry;
import org.tinylog.core.LogEntryValue;
/** DEV STAND-IN ONLY (base class for Forge's network log writer). */
public abstract class AbstractFormatPatternWriter {
    protected AbstractFormatPatternWriter(java.util.Map<String, String> properties) {}
    public java.util.Collection<LogEntryValue> getRequiredLogEntryValues() { return java.util.EnumSet.of(LogEntryValue.MESSAGE); }
    protected String render(LogEntry logEntry) { return logEntry.getMessage(); }
    public abstract void write(LogEntry logEntry) throws java.io.IOException;
    public abstract void flush() throws java.io.IOException;
    public abstract void close() throws java.io.IOException;
}
