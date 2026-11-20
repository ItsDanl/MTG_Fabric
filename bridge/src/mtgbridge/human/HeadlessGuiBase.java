package mtgbridge.human;

import forge.gamemodes.match.HostedMatch;
import forge.gui.download.GuiDownloadService;
import forge.gui.interfaces.IGuiBase;
import forge.gui.interfaces.IGuiGame;
import forge.item.PaperCard;
import forge.localinstance.skin.FSkinProp;
import forge.localinstance.skin.ISkinImage;
import forge.sound.IAudioClip;
import forge.sound.IAudioMusic;
import forge.util.FSerializableFunction;
import forge.util.ImageFetcher;
import org.jupnp.UpnpServiceConfiguration;

import java.io.File;
import java.util.ArrayList;
import java.util.Collection;
import java.util.List;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.function.Consumer;

/**
 * Tells Forge's GUI layer "there is no desktop window here".
 *
 * Forge's shared GUI code (forge-gui) expects an "IGuiBase" describing the app it runs in:
 * where its files are, how to show dialogs, play sounds, load images, etc.
 * We have no window, no sounds and no images here (Unity does all of that),
 * so most methods do nothing. The important ones:
 *  - getAssetsDir(): where Forge's res/ folder is.
 *  - invokeInEdt...(): Forge's "run this on the UI thread". We use one background thread as that "UI thread".
 *
 * Dialogs that ask a PLAYER something never come through here; they go through JsonGuiGame.
 */
public class HeadlessGuiBase implements IGuiBase {

    private final String assetsDir;
    // Our stand-in for the desktop "UI thread" (Swing calls it the EDT).
    private final ExecutorService uiThread = Executors.newSingleThreadExecutor(r -> {
        Thread t = new Thread(r, "headless-ui");
        t.setDaemon(true);
        return t;
    });
    private volatile Thread uiThreadRef;

    public HeadlessGuiBase(String assetsDir) {
        this.assetsDir = assetsDir.endsWith("/") ? assetsDir : assetsDir + "/";
        uiThread.execute(() -> uiThreadRef = Thread.currentThread());
    }

    // ---- Threading ----
    @Override public boolean isGuiThread() { return Thread.currentThread() == uiThreadRef; }
    @Override public void invokeInEdtNow(Runnable r) { if (isGuiThread()) r.run(); else uiThread.execute(r); }
    @Override public void invokeInEdtLater(Runnable r) { uiThread.execute(r); }
    @Override public void invokeInEdtAndWait(Runnable r) {
        if (isGuiThread()) { r.run(); return; }
        try { uiThread.submit(r).get(); } catch (Exception e) { throw new RuntimeException(e); }
    }
    @Override public void runBackgroundTask(String message, Runnable task) { new Thread(task, "bg-" + message).start(); }

    // ---- What app is this? ----
    @Override public boolean isRunningOnDesktop() { return true; }   // desktop rules (e.g. card loading), not mobile
    @Override public boolean isLibgdxPort() { return false; }
    @Override public String getCurrentVersion() { return "mtg-bridge"; }
    @Override public String getUserAgent() { return "MTG_Fabric bridge"; }
    @Override public String getAssetsDir() { return assetsDir; }

    // ---- Images, skins, sounds: Unity handles these, so: nothing ----
    @Override public ImageFetcher getImageFetcher() { return null; }
    @Override public ISkinImage getSkinIcon(FSkinProp skinProp) { return null; }
    @Override public ISkinImage getUnskinnedIcon(String path) { return null; }
    @Override public ISkinImage getCardArt(PaperCard card, boolean backFace) { return null; }
    @Override public ISkinImage createLayeredImage(PaperCard card, FSkinProp background, String overlayFilename, float opacity) { return null; }
    @Override public void clearImageCache() {}
    @Override public String encodeSymbols(String str, boolean formatReminderText) { return str; }
    @Override public int getAvatarCount() { return 0; }
    @Override public int getSleevesCount() { return 0; }
    @Override public float getScreenScale() { return 1f; }
    @Override public void preventSystemSleep(boolean preventSleep) {}
    @Override public boolean isSupportedAudioFormat(File file) { return false; }
    @Override public IAudioClip createAudioClip(String filename) { return null; }
    @Override public IAudioMusic createAudioMusic(String filename) { return null; }
    @Override public void startAltSoundSystem(String filename, boolean isSynchronized) {}

    // ---- App-level dialogs (not in-game player decisions). Log and pick safe defaults. ----
    @Override public void download(GuiDownloadService service, Consumer<Boolean> callback) { if (callback != null) callback.accept(false); }
    @Override public void copyToClipboard(String text) {}
    @Override public void browseToUrl(String url) {}
    @Override public void showCardList(String title, String message, List<PaperCard> list) { System.out.println("[forge] " + title + ": " + message); }
    @Override public boolean showBoxedProduct(String title, String message, List<PaperCard> list) { return false; }
    @Override public void showBugReportDialog(String title, String text, boolean showExitAppBtn) {
        System.err.println("[forge bug report] " + title + "\n" + text);
    }
    @Override public void showImageDialog(ISkinImage image, String message, String title) {}
    @Override public int showOptionDialog(String message, String title, FSkinProp icon, List<String> options, int defaultOption) {
        System.out.println("[forge app dialog, auto-answered] " + title + ": " + message + " -> " + (defaultOption >= 0 && options != null && defaultOption < options.size() ? options.get(defaultOption) : defaultOption));
        return defaultOption;
    }
    @Override public String showInputDialog(String message, String title, FSkinProp icon, String initialInput, List<String> inputOptions, boolean isNumeric) { return initialInput; }
    @Override public String showFileDialog(String title, String defaultDir) { return null; }
    @Override public File getSaveFile(File defaultFile) { return defaultFile; }
    @Override public <T> List<T> order(String title, String top, int remainingObjectsMin, int remainingObjectsMax, List<T> sourceChoices, List<T> destChoices) { return new ArrayList<>(sourceChoices); }
    @Override public <T> List<T> getChoices(String message, int min, int max, Collection<T> choices, Collection<T> selected, FSerializableFunction<T, String> display) {
        List<T> result = new ArrayList<>();
        for (T t : choices) { if (result.size() >= Math.max(min, 0)) break; result.add(t); }
        return result;
    }
    @Override public PaperCard chooseCard(String title, String message, List<PaperCard> list) { return list == null || list.isEmpty() ? null : list.get(0); }
    @Override public void showSpellShop() {}
    @Override public void showBazaar() {}

    // ---- Games ----
    @Override public IGuiGame getNewGuiGame() { return null; } // we create JsonGuiGame ourselves, one per human seat
    @Override public HostedMatch hostMatch() { return new HostedMatch(); }
    @Override public UpnpServiceConfiguration getUpnpPlatformService() { return null; }
    @Override public boolean hasNetGame() { return false; }
}
