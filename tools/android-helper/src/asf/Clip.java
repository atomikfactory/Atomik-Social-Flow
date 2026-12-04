package asf;

import android.content.ClipData;
import android.os.IBinder;
import android.util.Base64;
import java.lang.reflect.Method;
import java.nio.charset.StandardCharsets;

/**
 * Sets the device's primary clipboard through the hidden {@code IClipboard} AIDL interface,
 * bypassing {@code adb shell input text}'s inability to type non-ASCII characters (it throws
 * {@code NullPointerException} inside {@code InputShellCommand.sendText} on Android 17 for any
 * character outside printable ASCII). See docs/plan/10-pixel-11-field-fixes.md, finding F2.
 *
 * <p>Run as the shell user with {@code app_process} (never as a normal APK — this relies on the
 * shell UID's permission to call {@code IClipboard} directly):
 *
 * <pre>
 * CLASSPATH=/data/local/tmp/asf-clip.dex app_process /system/bin asf.Clip &lt;base64-utf8-text&gt;
 * </pre>
 *
 * <p>The caller must still focus the target field and send {@code input keyevent 279}
 * (KEYCODE_PASTE) afterwards; this helper only sets the clipboard, it does not paste it.
 *
 * <p>On success, prints {@code OK <n>} (the decoded text's character count) to stdout and exits 0.
 * On any failure it prints one line, {@code ERROR: <reason>}, to stderr and exits non-zero, so a
 * caller can tell success from failure without parsing stdout for anything but the literal prefix.
 *
 * <p>{@code IClipboard.setPrimaryClip}'s signature has changed across Android versions — most
 * recently gaining {@code attributionTag} and {@code deviceId} parameters (Android 17's proxy is
 * {@code setPrimaryClip(ClipData, String callingPackage, String attributionTag, int userId, int
 * deviceId)}) — so this locates and invokes it by reflection instead of compiling against one
 * fixed signature. It matches the first {@code setPrimaryClip} method found, fills every
 * {@link ClipData} parameter with the clip, the first {@code String} parameter with the calling
 * package name (any later {@code String} parameter, e.g. {@code attributionTag}, is left
 * {@code null}), and every {@code int} parameter (userId, deviceId, ...) with {@code 0}.
 */
public final class Clip {
    private static final String CALLING_PACKAGE = "com.android.shell";

    private Clip() {
    }

    public static void main(String[] args) {
        try {
            run(args);
        } catch (Throwable t) {
            System.err.println("ERROR: " + t);
            System.exit(1);
        }
    }

    private static void run(String[] args) throws Exception {
        if (args.length != 1) {
            throw new IllegalArgumentException("usage: asf.Clip <base64-utf8-text>");
        }

        String text = new String(Base64.decode(args[0], Base64.NO_WRAP), StandardCharsets.UTF_8);

        IBinder binder = (IBinder) Class.forName("android.os.ServiceManager")
            .getMethod("getService", String.class)
            .invoke(null, "clipboard");
        if (binder == null) {
            throw new IllegalStateException("ServiceManager.getService(\"clipboard\") returned null");
        }

        Object clipboard = Class.forName("android.content.IClipboard$Stub")
            .getMethod("asInterface", IBinder.class)
            .invoke(null, binder);

        Method setPrimaryClip = findSetPrimaryClip(clipboard.getClass());
        ClipData data = ClipData.newPlainText("asf", text);
        setPrimaryClip.invoke(clipboard, buildArguments(setPrimaryClip.getParameterTypes(), data));

        System.out.println("OK " + text.length());
    }

    private static Method findSetPrimaryClip(Class<?> clipboardInterface) {
        for (Method method : clipboardInterface.getMethods()) {
            if (method.getName().equals("setPrimaryClip")) {
                return method;
            }
        }

        throw new NoSuchMethodError("IClipboard.setPrimaryClip was not found on " + clipboardInterface);
    }

    // Fills a ClipData parameter with the clip, the first String parameter with the calling
    // package (any later String parameter -- e.g. attributionTag on newer Android -- with null),
    // and every int parameter (userId, deviceId, ...) with 0.
    private static Object[] buildArguments(Class<?>[] parameterTypes, ClipData data) {
        Object[] values = new Object[parameterTypes.length];
        boolean packageAssigned = false;
        for (int i = 0; i < parameterTypes.length; i++) {
            Class<?> type = parameterTypes[i];
            if (type == ClipData.class) {
                values[i] = data;
            } else if (type == String.class && !packageAssigned) {
                values[i] = CALLING_PACKAGE;
                packageAssigned = true;
            } else if (type == int.class) {
                values[i] = 0;
            }
        }

        return values;
    }
}
