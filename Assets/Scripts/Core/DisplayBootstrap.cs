using UnityEngine;

namespace Assets.Scripts.Core
{
    /// <summary>
    /// Build Windows / Mac / Linux : au lancement, cale la fenêtre plein écran sur l'écran où elle s'ouvre.
    /// Unity réapplique la résolution mémorisée lors du lancement précédent (registre) : avec plusieurs écrans
    /// de tailles ou de mises à l'échelle différentes, la fenêtre peut déborder sur le bureau ou les autres écrans.
    /// Sans effet dans l'éditeur ; un joueur qui choisit le mode fenêtré (Alt+Entrée) garde son choix.
    /// </summary>
    public static class DisplayBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void FitWindowToMonitor()
        {
#if UNITY_STANDALONE && !UNITY_EDITOR
            if (Screen.fullScreenMode == FullScreenMode.Windowed) return;

            var display = Screen.mainWindowDisplayInfo;
            if (display.width <= 0 || display.height <= 0) return;

            if (Screen.width != display.width || Screen.height != display.height || Screen.fullScreenMode != FullScreenMode.FullScreenWindow)
            {
                Debug.Log($"[Affichage] Fenêtre {Screen.width}x{Screen.height} ({Screen.fullScreenMode}) recalée sur l'écran \"{display.name}\" {display.width}x{display.height}");
                Screen.SetResolution(display.width, display.height, FullScreenMode.FullScreenWindow);
            }
#endif
        }
    }
}
