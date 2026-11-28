using System.Collections;
using System.IO;
using UnityEngine;

/// <summary>
/// A small picture of the game as it was saved (the UX pass of 2026-11-28: the Saved Games list was names and dates only), written next
/// to the save as its slot's .png (SaveStorage.PicturePathFor) at the end of the frame it was saved in, 320 by 180. Never in a test run or
/// a batch build. The Saved Games screen shows it on the save's row; a save without one shows a dark plate.
/// </summary>
public sealed class SavePicture : MonoBehaviour
{
    private const int Width = 320;
    private const int Height = 180;
    private static SavePicture runner;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => runner = null;

    /// <summary>Takes the picture for <paramref name="path"/> at the end of this frame.</summary>
    public static void Take(string path)
    {
        if (!Application.isPlaying || Application.isBatchMode || string.IsNullOrEmpty(path) || SceneTransition.IsBusy)
        {
            return;
        }

        if (runner == null)
        {
            var holder = new GameObject("Save Picture") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(holder);
            runner = holder.AddComponent<SavePicture>();
        }

        runner.StartCoroutine(runner.Capture(path));
    }

    private IEnumerator Capture(string path)
    {
        // The menus and the HUD off for the one frame the picture is taken from: the pause menu or the Saved Games screen isn't the
        // game (review 2026-11-28).
        var hidden = new System.Collections.Generic.List<Canvas>();
        foreach (Canvas canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
        {
            if (canvas.enabled && canvas.isRootCanvas && canvas.renderMode != RenderMode.WorldSpace)
            {
                canvas.enabled = false;
                hidden.Add(canvas);
            }
        }

        yield return new WaitForEndOfFrame();
        Texture2D screen = ScreenCapture.CaptureScreenshotAsTexture();
        foreach (Canvas canvas in hidden)
        {
            if (canvas != null)
            {
                canvas.enabled = true;
            }
        }

        RenderTexture small = RenderTexture.GetTemporary(Width, Height, 0);
        RenderTexture before = RenderTexture.active;
        Graphics.Blit(screen, small);
        RenderTexture.active = small;
        var picture = new Texture2D(Width, Height, TextureFormat.RGB24, false);
        picture.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
        picture.Apply();
        RenderTexture.active = before;
        RenderTexture.ReleaseTemporary(small);
        try
        {
            File.WriteAllBytes(path, picture.EncodeToJPG(85));
        }
        catch (IOException exception)
        {
            Debug.LogWarning($"The save's picture couldn't be written: {exception.Message}");
        }
        finally
        {
            Destroy(screen);
            Destroy(picture);
        }
    }

    /// <summary>The picture saved for a slot, as a sprite the caller destroys (with its texture), or null.</summary>
    public static Sprite Load(string path)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
        {
            return null;
        }

        var texture = new Texture2D(2, 2, TextureFormat.RGB24, false);
        if (!texture.LoadImage(File.ReadAllBytes(path)))
        {
            Destroy(texture);
            return null;
        }

        return Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f));
    }
}
