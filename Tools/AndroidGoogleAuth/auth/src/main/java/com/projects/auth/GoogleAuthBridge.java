package com.projects.auth;

import android.app.Activity;
import android.content.MutableContextWrapper;
import android.os.CancellationSignal;
import android.os.Handler;
import android.os.Looper;
import android.util.Log;
import androidx.annotation.NonNull;
import androidx.credentials.ClearCredentialStateRequest;
import androidx.credentials.Credential;
import androidx.credentials.CredentialManager;
import androidx.credentials.CredentialManagerCallback;
import androidx.credentials.CustomCredential;
import androidx.credentials.GetCredentialRequest;
import androidx.credentials.GetCredentialResponse;
import androidx.credentials.exceptions.ClearCredentialException;
import androidx.credentials.exceptions.GetCredentialCancellationException;
import androidx.credentials.exceptions.GetCredentialException;
import com.google.android.libraries.identity.googleid.GetSignInWithGoogleOption;
import com.google.android.libraries.identity.googleid.GoogleIdTokenCredential;
import java.util.concurrent.ConcurrentHashMap;
import java.util.concurrent.Executor;

/** Google ID tokens are returned to Unity for server verification, never logged. */
public final class GoogleAuthBridge {
    public interface Callback { void success(String idToken); void cancelled(); void failure(); }
    private static final ConcurrentHashMap<String, CancellationSignal> requests = new ConcurrentHashMap<>();
    private static final Executor mainExecutor = command -> new Handler(Looper.getMainLooper()).post(command);
    private GoogleAuthBridge() { }

    private static void devTrace(Activity activity, String stage) {
        if (activity != null && "com.ninedragonsgames.shootshoothero.dev".equals(activity.getPackageName()))
            Log.i("ProjectSGoogleAuth", stage);
    }

    public static boolean isAvailable() { return true; }

    public static void begin(Activity activity, String serverClientId, String nonce, String requestId, Callback callback) {
        if (activity == null || activity.isFinishing() || activity.isDestroyed() || serverClientId == null
                || serverClientId.isEmpty() || nonce == null || nonce.isEmpty()
                || requestId == null || requestId.isEmpty() || callback == null) {
            if (callback != null) callback.failure();
            return;
        }
        final CancellationSignal signal = new CancellationSignal();
        if (requests.putIfAbsent(requestId, signal) != null) { callback.failure(); return; }
        activity.runOnUiThread(() -> {
            if (signal.isCanceled()) { requests.remove(requestId, signal); return; }
            try {
                GetSignInWithGoogleOption option = new GetSignInWithGoogleOption.Builder(serverClientId)
                        .setNonce(nonce).build();
                GetCredentialRequest request = new GetCredentialRequest.Builder().addCredentialOption(option).build();
                CredentialManager.create(activity).getCredentialAsync(new MutableContextWrapper(activity), request,
                        signal, mainExecutor, new CredentialManagerCallback<GetCredentialResponse, GetCredentialException>() {
                            @Override public void onResult(GetCredentialResponse result) {
                                if (!requests.remove(requestId, signal)) return;
                                devTrace(activity, "credential_result");
                                try {
                                    Credential credential = result.getCredential();
                                    if (!(credential instanceof CustomCredential)
                                            || !GoogleIdTokenCredential.TYPE_GOOGLE_ID_TOKEN_CREDENTIAL.equals(credential.getType())) {
                                        devTrace(activity, "unexpected_credential_type");
                                        callback.failure(); return;
                                    }
                                    String token = GoogleIdTokenCredential.createFrom(credential.getData()).getIdToken();
                                    if (token == null || token.isEmpty()) {
                                        devTrace(activity, "empty_token"); callback.failure();
                                    } else {
                                        devTrace(activity, "token_received"); callback.success(token);
                                    }
                                } catch (Exception error) { devTrace(activity, "credential_result_failed"); callback.failure(); }
                            }
                            @Override public void onError(@NonNull GetCredentialException error) {
                                if (!requests.remove(requestId, signal)) return;
                                devTrace(activity, error instanceof GetCredentialCancellationException
                                        ? "credential_cancelled" : "credential_failed");
                                if (error instanceof GetCredentialCancellationException) callback.cancelled(); else callback.failure();
                            }
                        });
            } catch (Exception error) {
                if (requests.remove(requestId, signal)) { devTrace(activity, "credential_start_failed"); callback.failure(); }
            }
        });
    }

    public static void cancel(String requestId) {
        CancellationSignal signal = requests.remove(requestId);
        if (signal != null) signal.cancel();
    }

    public static void signOut(Activity activity) {
        if (activity == null) return;
        try {
            CredentialManager.create(activity.getApplicationContext()).clearCredentialStateAsync(
                    new ClearCredentialStateRequest(), null, mainExecutor,
                    new CredentialManagerCallback<Void, ClearCredentialException>() {
                        @Override public void onResult(Void ignored) { }
                        @Override public void onError(@NonNull ClearCredentialException ignored) { }
                    });
        } catch (Exception ignored) { }
    }
}
