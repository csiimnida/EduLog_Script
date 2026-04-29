using System;
using UnityEngine;

namespace Code.Android
{
    /// <summary>
    /// Provides access to Android SSAID (ANDROID_ID).
    /// Note: On Android 8.0+ the SSAID is scoped per app-signing key, user, and device.
    /// </summary>
    public static class SsaidProvider
    {
        private const string EditorCacheKey = "SsaidProvider_EditorStableId";

        /// <summary>
        /// Gets the SSAID (ANDROID_ID) string on Android. On non-Android platforms returns a stable, editor-only value.
        /// </summary>
        public static string GetSsaid()
        {
            if (Application.platform != RuntimePlatform.Android)
            {
                // Provide a stable value for editor/testing without relying on deprecated identifiers.
                if (!PlayerPrefs.HasKey(EditorCacheKey))
                {
                    PlayerPrefs.SetString(EditorCacheKey, Guid.NewGuid().ToString("N"));
                    PlayerPrefs.Save();
                }
                return PlayerPrefs.GetString(EditorCacheKey, string.Empty);
            }

            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var contentResolver = activity.Call<AndroidJavaObject>("getContentResolver"))
                using (var secure = new AndroidJavaClass("android.provider.Settings$Secure"))
                {
                    string ssaid = secure.CallStatic<string>("getString", contentResolver, "android_id");
                    return ssaid ?? string.Empty;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"SsaidProvider.GetSsaid failed: {e.Message}");
                return string.Empty;
            }
        }
    }
}
