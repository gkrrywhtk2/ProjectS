package com.projects.auth;

import static org.junit.Assert.*;
import android.content.Context;
import androidx.test.ext.junit.runners.AndroidJUnit4;
import androidx.test.platform.app.InstrumentationRegistry;
import java.security.KeyStore;
import org.junit.After;
import org.junit.Before;
import org.junit.Test;
import org.junit.runner.RunWith;

/** Run only as this standalone library's isolated Android test application. */
@RunWith(AndroidJUnit4.class)
public final class SecureSessionStoreDeviceTest {
    private static final String NAME = "google.test-pool";
    private static final String PREFS = "projects.google.secure-session.v1";
    private static final String ALIAS = "projects.google.session.aes.v1";
    private Context context;

    @Before public void setup() throws Exception {
        context = InstrumentationRegistry.getInstrumentation().getTargetContext();
        // Never clear credentials in a production or development game app.
        assertTrue("A separate test application is required", context.getPackageName().startsWith("com.projects.auth.test"));
        context.getSharedPreferences(PREFS, Context.MODE_PRIVATE).edit().clear().commit();
        KeyStore store = KeyStore.getInstance("AndroidKeyStore"); store.load(null); store.deleteEntry(ALIAS);
    }
    @After public void cleanup() throws Exception {
        if (context == null || !context.getPackageName().startsWith("com.projects.auth.test")) return;
        context.getSharedPreferences(PREFS, Context.MODE_PRIVATE).edit().clear().commit();
        KeyStore store = KeyStore.getInstance("AndroidKeyStore"); store.load(null); store.deleteEntry(ALIAS);
    }

    @Test public void encryptedStateSurvivesRepeatedReadsAndCanBeRemoved() {
        String json = "{\"token\":\"local-test-token\"}";
        assertTrue(SecureSessionStore.write(context, NAME, json));
        String ciphertext = context.getSharedPreferences(PREFS, Context.MODE_PRIVATE).getString(NAME, null);
        assertNotNull(ciphertext); assertFalse(ciphertext.contains("local-test-token"));
        assertEquals(json, SecureSessionStore.read(context, NAME));
        assertEquals(json, SecureSessionStore.read(context, NAME));
        assertTrue(SecureSessionStore.write(context, NAME, null));
        assertNull(SecureSessionStore.read(context, NAME));
    }

    @Test public void restoredCiphertextWithoutDeviceKeyRequiresNewAuthentication() throws Exception {
        assertTrue(SecureSessionStore.write(context, NAME, "first-session"));
        KeyStore store = KeyStore.getInstance("AndroidKeyStore"); store.load(null); store.deleteEntry(ALIAS);
        try { SecureSessionStore.read(context, NAME); fail("Expected a missing-key failure"); }
        catch (IllegalStateException expected) { }
        assertFalse(SecureSessionStore.write(context, NAME, "replacement"));
        assertTrue(SecureSessionStore.write(context, NAME, null));
        assertTrue(SecureSessionStore.write(context, NAME, "fresh-authenticated-session"));
        assertEquals("fresh-authenticated-session", SecureSessionStore.read(context, NAME));
    }

    @Test public void tamperedCiphertextFailsClosed() {
        assertTrue(SecureSessionStore.write(context, NAME, "first-session"));
        context.getSharedPreferences(PREFS, Context.MODE_PRIVATE).edit().putString(NAME, "invalid").commit();
        try { SecureSessionStore.read(context, NAME); fail("Expected a ciphertext failure"); }
        catch (IllegalStateException expected) { }
    }

    @Test public void freshVerifiedLoginRecoversFromPartialRestoreWithoutDeletingOtherEntries() throws Exception {
        assertTrue(SecureSessionStore.write(context, NAME, "old-session"));
        String other = "google.other-pool";
        assertTrue(SecureSessionStore.write(context, other, "other-session"));
        String otherCiphertext = context.getSharedPreferences(PREFS, Context.MODE_PRIVATE).getString(other, null);
        KeyStore store = KeyStore.getInstance("AndroidKeyStore"); store.load(null); store.deleteEntry(ALIAS);
        // The ordinary refresh path cannot replace the lost key.
        assertFalse(SecureSessionStore.write(context, NAME, "not-yet-authenticated"));
        assertTrue(SecureSessionStore.writeAuthenticated(context, NAME, "fresh-verified-session"));
        assertEquals("fresh-verified-session", SecureSessionStore.read(context, NAME));
        assertEquals(otherCiphertext, context.getSharedPreferences(PREFS, Context.MODE_PRIVATE).getString(other, null));
        try { SecureSessionStore.read(context, other); fail("Old ciphertext should not decrypt with the new key"); }
        catch (IllegalStateException expected) { }
    }
}
