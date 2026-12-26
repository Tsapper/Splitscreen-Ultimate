package tsapper.splitscreen_ultimate.client.session;

import com.google.gson.*;
import java.io.*;
import java.net.*;
import java.nio.charset.StandardCharsets;
import java.util.concurrent.*;
import java.util.function.Consumer;

/** Bounded background IO. Minecraft callbacks are scheduled by the receiver, never by this class. */
public final class IpcClient implements AutoCloseable {
    public static final Gson GSON = new Gson();
    // The diagnostic run can retain a longer backlog to observe recovery after a long stall.
    private final BlockingQueue<String> outgoing = new ArrayBlockingQueue<>(
            Boolean.getBoolean("splitscreen.smoke.play.history") ? 4096 : 512);
    private volatile Socket socket;
    private volatile boolean closed;
    private final boolean trace = Boolean.getBoolean("splitscreen.smoke.play");
    private volatile long writeStarted;
    private volatile long writeCompleted;
    private final Consumer<String> failure;
    public IpcClient(LaunchConfig config, long hwnd, Consumer<JsonObject> receiver, Consumer<String> failure) {
        this.failure = failure;
        startDaemon("splitscreen-ipc", () -> {
            try {
                Socket connection = new Socket(); socket = connection;
                // NeoForge can prefer IPv6 for localhost; the launcher's IPC listener binds IPv4 explicitly.
                connection.connect(new InetSocketAddress(LaunchConfig.LOOPBACK, config.port()), 10_000);
                connection.setTcpNoDelay(true);
                var writer = new BufferedWriter(new OutputStreamWriter(connection.getOutputStream(), StandardCharsets.UTF_8));
                JsonObject hello = message("hello");
                hello.addProperty("version", 5); hello.addProperty("session", config.session());
                hello.addProperty("instance", config.instance()); hello.addProperty("token", config.token());
                hello.addProperty("slot", config.slot()); hello.addProperty("hwnd", Long.toUnsignedString(hwnd));
                writer.write(hello.toString()); writer.newLine(); writer.flush();
                startDaemon("splitscreen-ipc-writer", () -> {
                    try {
                        while (!closed) { String line = outgoing.poll(1, TimeUnit.SECONDS); if (line != null) {
                            if (trace) writeStarted = System.currentTimeMillis();
                            writer.write(line); writer.newLine(); writer.flush();
                            if (trace) {
                                writeCompleted = System.currentTimeMillis();
                                if (writeCompleted - writeStarted >= 100)
                                    tsapper.splitscreen_ultimate.SplitscreenUltimateMod.LOGGER.info(
                                            "SPLITSCREEN_PLAY writer at={} duration={} queued={}", writeStarted, writeCompleted - writeStarted, outgoing.size());
                            }
                        } }
                    } catch (Exception e) { fail(e); }
                });
                var reader = new BufferedReader(new InputStreamReader(connection.getInputStream(), StandardCharsets.UTF_8));
                while (!closed) {
                    String line = readLine(reader);
                    if (line == null) throw new EOFException("Launcher disconnected");
                    receiver.accept(GSON.fromJson(line, JsonObject.class));
                }
            } catch (Exception e) { fail(e); }
        });
    }
    private static void startDaemon(String name, Runnable work) {
        Thread thread = new Thread(work, name);
        thread.setDaemon(true);
        thread.start();
    }
    private static String readLine(Reader reader) throws IOException {
        var line = new StringBuilder(); int c;
        while ((c = reader.read()) != -1 && c != '\n') {
            if (line.length() >= 65536) throw new IOException("IPC frame too large");
            if (c != '\r') line.append((char)c);
        }
        return c == -1 && line.isEmpty() ? null : line.toString();
    }
    public static JsonObject message(String type) { var m = new JsonObject(); m.addProperty("type", type); return m; }
    public void send(JsonObject message) {
        if (!closed && !outgoing.offer(message.toString())) {
            if (trace) tsapper.splitscreen_ultimate.SplitscreenUltimateMod.LOGGER.error(
                    "SPLITSCREEN_PLAY overflow at={} lastWriteStart={} lastWriteEnd={}", System.currentTimeMillis(), writeStarted, writeCompleted);
            fail(new IOException("IPC output overflow"));
        }
    }
    private synchronized void fail(Exception e) {
        if (closed) return;
        close(); failure.accept(e.getMessage() == null ? e.toString() : e.getMessage());
    }
    public synchronized void close() {
        closed = true;
        try { if (socket != null) socket.close(); } catch (IOException ignored) { }
    }
}
