package com.projects.auth;

import android.content.Context;
import android.content.SharedPreferences;
import android.security.keystore.KeyGenParameterSpec;
import android.security.keystore.KeyProperties;
import android.util.Base64;
import java.nio.charset.StandardCharsets;
import java.security.KeyStore;
import java.util.Arrays;
import javax.crypto.Cipher;
import javax.crypto.KeyGenerator;
import javax.crypto.SecretKey;
import javax.crypto.spec.GCMParameterSpec;

/** Encrypted session state; Android Keystore keys are never stored in preferences. */
public final class SecureSessionStore {
    private static final String PREFS = "projects.google.secure-session.v1";
    private static final String ALIAS = "projects.google.session.aes.v1";
    private static final int IV_BYTES = 12;
    private SecureSessionStore() { }

    private static void validate(String key) {
        if (key == null || !key.startsWith("google.") || key.length() > 256)
            throw new IllegalArgumentException("Invalid session key.");
    }

    private static SecretKey key(boolean create) throws Exception {
        KeyStore store = KeyStore.getInstance("AndroidKeyStore");
        store.load(null);
        if (store.containsAlias(ALIAS)) return (SecretKey) store.getKey(ALIAS, null);
        if (!create) throw new IllegalStateException("Session encryption key unavailable.");
        KeyGenerator generator = KeyGenerator.getInstance(KeyProperties.KEY_ALGORITHM_AES, "AndroidKeyStore");
        generator.init(new KeyGenParameterSpec.Builder(ALIAS, KeyProperties.PURPOSE_ENCRYPT | KeyProperties.PURPOSE_DECRYPT)
                .setBlockModes(KeyProperties.BLOCK_MODE_GCM).setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE)
                .setRandomizedEncryptionRequired(true).build());
        return generator.generateKey();
    }

    public static synchronized String read(Context context, String name) {
        validate(name);
        SharedPreferences prefs = context.getApplicationContext().getSharedPreferences(PREFS, Context.MODE_PRIVATE);
        String encoded = prefs.getString(name, null);
        if (encoded == null) return null;
        try {
            byte[] data = Base64.decode(encoded, Base64.NO_WRAP);
            if (data.length <= IV_BYTES + 16) throw new IllegalStateException("Invalid session ciphertext.");
            Cipher cipher = Cipher.getInstance("AES/GCM/NoPadding");
            cipher.init(Cipher.DECRYPT_MODE, key(false), new GCMParameterSpec(128, data, 0, IV_BYTES));
            cipher.updateAAD(name.getBytes(StandardCharsets.UTF_8));
            return new String(cipher.doFinal(data, IV_BYTES, data.length - IV_BYTES), StandardCharsets.UTF_8);
        } catch (Exception error) { throw new IllegalStateException("Encrypted session unavailable."); }
    }

    public static synchronized boolean write(Context context, String name, String value) {
        return writeValue(context, name, value, false);
    }

    /** Only after a fresh server-verified Google sign-in; never for refresh retry. */
    public static synchronized boolean writeAuthenticated(Context context, String name, String value) {
        if (value == null) return false;
        return writeValue(context, name, value, true);
    }

    private static boolean writeValue(Context context, String name, String value, boolean authenticated) {
        validate(name);
        SharedPreferences prefs = context.getApplicationContext().getSharedPreferences(PREFS, Context.MODE_PRIVATE);
        if (value == null) return prefs.edit().remove(name).commit();
        try {
            // Ordinary retries must never replace a missing key. Fresh server-
            // verified authentication may replace only this session's ciphertext.
            SecretKey secret = key(authenticated || prefs.getAll().isEmpty());
            Cipher cipher = Cipher.getInstance("AES/GCM/NoPadding");
            cipher.init(Cipher.ENCRYPT_MODE, secret);
            cipher.updateAAD(name.getBytes(StandardCharsets.UTF_8));
            byte[] iv = cipher.getIV();
            if (iv == null || iv.length != IV_BYTES) return false;
            byte[] encrypted = cipher.doFinal(value.getBytes(StandardCharsets.UTF_8));
            byte[] data = Arrays.copyOf(iv, iv.length + encrypted.length);
            System.arraycopy(encrypted, 0, data, iv.length, encrypted.length);
            return prefs.edit().putString(name, Base64.encodeToString(data, Base64.NO_WRAP)).commit();
        } catch (Exception error) { return false; }
    }
}
