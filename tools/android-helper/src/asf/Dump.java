package asf;

import android.app.UiAutomation;
import android.graphics.Rect;
import android.os.HandlerThread;
import android.os.Looper;
import android.view.accessibility.AccessibilityNodeInfo;
import java.lang.reflect.Constructor;

/**
 * Prints the active window's accessibility tree in {@code uiautomator dump}'s XML format, but
 * <em>without</em> waiting for the UI to go idle first. {@code uiautomator dump} gives up with
 * "ERROR: could not get idle state." while a video preview plays (YouTube's trim screen, TikTok's
 * feed, Instagram's Reels timeline on Android 17), which left the automations tapping blind at a
 * guessed point; on the Instagram timeline that guess closes the timeline instead of pausing it
 * (docs/plan/10-pixel-11-field-fixes.md). The tree of a playing screen is perfectly readable; only
 * the idle wait fails.
 *
 * <p>Run as the shell user with {@code app_process}, like {@link Clip}:
 *
 * <pre>
 * CLASSPATH=/data/local/tmp/asf-clip.dex app_process /system/bin asf.Dump
 * </pre>
 *
 * <p>Connects a {@link UiAutomation} the same way {@code /system/bin/uiautomator} does (hidden
 * {@code UiAutomationConnection}, a looper thread), reads {@code getRootInActiveWindow()}, and
 * serializes it with the attributes {@code AccessibilityNodeInfoDumper} writes, including its
 * {@code NAF} rule (clickable and enabled, no text and no content description anywhere in the
 * subtree, not a GridView/GridLayout/ListView/TableLayout), which the selector catalogs rely on.
 * Only children that are visible to the user are written, as the platform dumper does. Always
 * disconnects, so a later {@code uiautomator dump} can register its own connection.
 *
 * <p>On success prints the XML to stdout and exits 0; on failure prints {@code ERROR: <reason>} to
 * stderr and exits non-zero.
 */
public final class Dump {
    private static final String[] NAF_EXCLUDED_CLASSES = {
        "android.widget.GridView", "android.widget.GridLayout", "android.widget.ListView", "android.widget.TableLayout",
    };

    private Dump() {
    }

    public static void main(String[] args) {
        try {
            System.out.println(dumpActiveWindow());
            System.out.flush();
            System.exit(0);
        } catch (Throwable t) {
            System.err.println("ERROR: " + t);
            System.exit(1);
        }
    }

    private static String dumpActiveWindow() throws Exception {
        Looper.prepareMainLooper();
        HandlerThread thread = new HandlerThread("asf-dump");
        thread.start();
        Class<?> connectionInterface = Class.forName("android.app.IUiAutomationConnection");
        Object connection = Class.forName("android.app.UiAutomationConnection").getDeclaredConstructor().newInstance();
        Constructor<UiAutomation> constructor = UiAutomation.class.getDeclaredConstructor(Looper.class, connectionInterface);
        constructor.setAccessible(true);
        UiAutomation automation = constructor.newInstance(thread.getLooper(), connection);
        UiAutomation.class.getDeclaredMethod("connect").invoke(automation);
        try {
            AccessibilityNodeInfo root = null;
            for (int attempt = 0; attempt < 30 && root == null; attempt++) {
                root = automation.getRootInActiveWindow();
                if (root == null) {
                    Thread.sleep(100);
                }
            }

            if (root == null) {
                throw new IllegalStateException("no active window");
            }

            StringBuilder xml = new StringBuilder("<?xml version='1.0' encoding='UTF-8' standalone='yes' ?><hierarchy rotation=\"0\">");
            appendNode(root, 0, xml);
            xml.append("</hierarchy>");
            return xml.toString();
        } finally {
            UiAutomation.class.getDeclaredMethod("disconnect").invoke(automation);
            thread.quitSafely();
        }
    }

    private static void appendNode(AccessibilityNodeInfo node, int index, StringBuilder xml) {
        Rect bounds = new Rect();
        node.getBoundsInScreen(bounds);
        xml.append("<node index=\"").append(index).append('"');
        attribute(xml, "text", node.getText());
        attribute(xml, "resource-id", node.getViewIdResourceName());
        attribute(xml, "class", node.getClassName());
        attribute(xml, "package", node.getPackageName());
        attribute(xml, "content-desc", node.getContentDescription());
        attribute(xml, "checkable", String.valueOf(node.isCheckable()));
        attribute(xml, "checked", String.valueOf(node.isChecked()));
        attribute(xml, "clickable", String.valueOf(node.isClickable()));
        attribute(xml, "enabled", String.valueOf(node.isEnabled()));
        attribute(xml, "focusable", String.valueOf(node.isFocusable()));
        attribute(xml, "focused", String.valueOf(node.isFocused()));
        attribute(xml, "scrollable", String.valueOf(node.isScrollable()));
        attribute(xml, "long-clickable", String.valueOf(node.isLongClickable()));
        attribute(xml, "password", String.valueOf(node.isPassword()));
        attribute(xml, "selected", String.valueOf(node.isSelected()));
        if (!isNafExcluded(node) && !hasTextOrDescription(node)) {
            attribute(xml, "NAF", "true");
        }

        xml.append(" bounds=\"[").append(bounds.left).append(',').append(bounds.top).append("][")
            .append(bounds.right).append(',').append(bounds.bottom).append("]\"");

        int childCount = node.getChildCount();
        if (childCount == 0) {
            xml.append(" />");
            return;
        }

        xml.append('>');
        for (int i = 0; i < childCount; i++) {
            AccessibilityNodeInfo child = node.getChild(i);
            if (child != null && child.isVisibleToUser()) {
                appendNode(child, i, xml);
            }
        }

        xml.append("</node>");
    }

    /** {@code AccessibilityNodeInfoDumper.nafCheck}: a clickable, enabled node counts as accessible when it,
     * or any descendant, carries a text or a content description. */
    private static boolean hasTextOrDescription(AccessibilityNodeInfo node) {
        boolean candidate = node.isClickable() && node.isEnabled() && isEmpty(node.getContentDescription()) && isEmpty(node.getText());
        return !candidate || childHasTextOrDescription(node);
    }

    private static boolean childHasTextOrDescription(AccessibilityNodeInfo node) {
        for (int i = 0; i < node.getChildCount(); i++) {
            AccessibilityNodeInfo child = node.getChild(i);
            if (child == null || !child.isVisibleToUser()) {
                continue;
            }

            if (!isEmpty(child.getContentDescription()) || !isEmpty(child.getText()) || childHasTextOrDescription(child)) {
                return true;
            }
        }

        return false;
    }

    private static boolean isNafExcluded(AccessibilityNodeInfo node) {
        CharSequence className = node.getClassName();
        if (className == null) {
            return false;
        }

        for (String excluded : NAF_EXCLUDED_CLASSES) {
            if (className.toString().endsWith(excluded)) {
                return true;
            }
        }

        return false;
    }

    private static boolean isEmpty(CharSequence value) {
        return value == null || value.length() == 0;
    }

    private static void attribute(StringBuilder xml, String name, CharSequence value) {
        xml.append(' ').append(name).append("=\"");
        if (value != null) {
            for (int i = 0; i < value.length(); i++) {
                char ch = value.charAt(i);
                switch (ch) {
                    case '&': xml.append("&amp;"); break;
                    case '<': xml.append("&lt;"); break;
                    case '>': xml.append("&gt;"); break;
                    case '"': xml.append("&quot;"); break;
                    case '\'': xml.append("&apos;"); break;
                    case '\n': xml.append("&#10;"); break;
                    case '\r': xml.append("&#13;"); break;
                    case '\t': xml.append("&#9;"); break;
                    default: xml.append(ch < 0x20 ? '?' : ch);
                }
            }
        }

        xml.append('"');
    }
}
