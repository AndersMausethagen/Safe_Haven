using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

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
    // Two saves of one slot in the same second (a save, then the raid launch's autosave) wrote the same file at once and one failed
    // with a sharing violation; the writes take turns instead. Holds no state, so nothing to reset between Play sessions.
    private static readonly object WriteLock = new object();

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
        foreach (Canvas canvas in FindObjectsByType<Canvas>())
        {
            if (canvas.enabled && canvas.isRootCanvas && canvas.renderMode != RenderMode.WorldSpace)
            {
                canvas.enabled = false;
                hidden.Add(canvas);
            }
        }

        // Copied and made small on the GPU, read back without waiting and encoded off the main thread: the whole-screen copy read
        // back at once and encoded here held a save's frame 54 ms at 5120x1440 (Docs/PerformanceResearch_2026-11-30.md, item 2).
        RenderTexture full;
        try
        {
            yield return new WaitForEndOfFrame();
            full = RenderTexture.GetTemporary(Mathf.Max(1, Screen.width), Mathf.Max(1, Screen.height), 0);
            ScreenCapture.CaptureScreenshotIntoRenderTexture(full);
        }
        finally
        {
            // The HUD comes back whatever happened to the picture.
            foreach (Canvas canvas in hidden)
            {
                if (canvas != null)
                {
                    canvas.enabled = true;
                }
            }
        }

        RenderTexture small = RenderTexture.GetTemporary(Width, Height, 0);
        // The capture is upside down where textures start at the top (Direct3D, Vulkan, Metal).
        if (SystemInfo.graphicsUVStartsAtTop)
        {
            Graphics.Blit(full, small, new Vector2(1f, -1f), new Vector2(0f, 1f));
        }
        else
        {
            Graphics.Blit(full, small);
        }

        RenderTexture.ReleaseTemporary(full);
        AsyncGPUReadback.Request(small, 0, TextureFormat.RGB24, request =>
        {
            RenderTexture.ReleaseTemporary(small);
            if (request.hasError)
            {
                Debug.LogWarning("The save's picture couldn't be read back.");
                return;
            }

            byte[] pixels = request.GetData<byte>().ToArray();
            System.Threading.Tasks.Task.Run(() =>
            {
                // Written aside and moved into place, so the Saved Games screen never reads half a picture.
                string writing = path + ".writing";
                byte[] jpg = ImageConversion.EncodeArrayToJPG(pixels, GraphicsFormat.R8G8B8_UNorm, Width, Height, 0, 85);
                lock (WriteLock)
                {
                    try
                    {
                        File.WriteAllBytes(writing, jpg);
                        if (File.Exists(path))
                        {
                            File.Delete(path);
                        }

                        File.Move(writing, path);
                    }
                    catch (System.Exception exception)
                    {
                        Debug.LogWarning($"The save's picture couldn't be written: {exception.Message}");
                    }
                }
            });
        });
    }

    /// <summary>The picture saved for a slot, as a sprite the caller destroys (with its texture), or null.</summary>
    public static Sprite Load(string path)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
        {
            return null;
        }

        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(path);
        }
        catch (IOException)
        {
            return null; // being replaced this moment: the row shows its plate
        }

        var texture = new Texture2D(2, 2, TextureFormat.RGB24, false);
        if (!texture.LoadImage(bytes))
        {
            Destroy(texture);
            return null;
        }

        return Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f));
    }
}
