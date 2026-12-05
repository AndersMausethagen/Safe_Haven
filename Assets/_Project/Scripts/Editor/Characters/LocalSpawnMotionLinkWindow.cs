using System;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEditor;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

/// <summary>
/// Safe Haven › Tools › LocalSpawn Motion Link (2026-12-05): a game character in its own preview, moved by LocalSpawn's
/// Motion tab. Live: it follows the live pose LocalSpawn streams on 127.0.0.1 (<see cref="LocalSpawnMotionPose"/>
/// moves it through Mecanim, as the game would). Clip: it plays a finished clip from the Custom animations folder
/// (<see cref="CustomClipImport.Folder"/>) on the character. The window draws in a preview scene of its own, so the
/// open scene is never touched or dirtied.
/// </summary>
public sealed class LocalSpawnMotionLinkWindow : EditorWindow
{
    private const string DefaultCharacter = "Assets/StylizedCharacter/Meshes/Character/Human/Male/SK_Hu_M_FullBody.fbx";
    private const int DefaultPort = 47811;

    private enum Mode
    {
        Live,
        Clip,
    }

    [SerializeField] private GameObject character;
    [SerializeField] private AnimationClip clip;
    [SerializeField] private Mode mode = Mode.Live;
    [SerializeField] private int port = DefaultPort;
    [SerializeField] private float yaw = 200f;
    [SerializeField] private float pitch = 8f;
    [SerializeField] private float zoom = 1f;

    private PreviewRenderUtility preview;
    private GameObject instance;
    private Animator animator;
    private readonly LocalSpawnMotionPose body = new LocalSpawnMotionPose();

    private Thread reader;
    private volatile bool reading;
    private readonly object gate = new object();
    private string pendingSkeleton;
    private string pendingPose;
    private string latestSkeleton;
    private string builtSkeleton;
    private string status = "Not connected";
    private bool connected;
    private double lastPose;

    private PlayableGraph graph;
    private AnimationClipPlayable clipPlayable;
    private bool playing = true;
    private float clipTime;
    private double lastTick;

    [MenuItem("Safe Haven/Tools/LocalSpawn Motion Link")]
    public static void Open()
    {
        GetWindow<LocalSpawnMotionLinkWindow>("Motion Link").Show();
    }

    private void OnEnable()
    {
        if (character == null)
        {
            character = AssetDatabase.LoadAssetAtPath<GameObject>(DefaultCharacter);
        }

        EditorApplication.update += Tick;
        lastTick = EditorApplication.timeSinceStartup;
        if (mode == Mode.Live)
        {
            Connect(); // waits quietly for LocalSpawn until its Motion tab streams
        }
    }

    private void OnDisable()
    {
        EditorApplication.update -= Tick;
        Disconnect();
        StopClip();
        body.Dispose();
        if (instance != null)
        {
            DestroyImmediate(instance);
        }

        preview?.Cleanup();
        preview = null;
    }

    // ------------------------------------------------------------ the character in the preview

    private void EnsurePreview()
    {
        if (preview == null)
        {
            preview = new PreviewRenderUtility();
            preview.camera.fieldOfView = 30f;
            preview.camera.nearClipPlane = 0.05f;
            preview.camera.farClipPlane = 100f;
            preview.lights[0].intensity = 1.2f;
            preview.lights[0].transform.rotation = Quaternion.Euler(35f, 140f, 0f);
            preview.lights[1].intensity = 0.6f;
            preview.ambientColor = new Color(0.35f, 0.35f, 0.38f);
        }

        if (instance == null && character != null)
        {
            instance = Instantiate(character);
            instance.hideFlags = HideFlags.HideAndDontSave;
            instance.transform.position = Vector3.zero;
            instance.transform.rotation = Quaternion.identity;
            preview.AddSingleGO(instance);
            animator = instance.GetComponentInChildren<Animator>();
            if (animator == null)
            {
                animator = instance.AddComponent<Animator>();
            }

            if (animator.avatar == null)
            {
                animator.avatar = AvatarOf(character);
            }

            animator.applyRootMotion = false;
            if (mode == Mode.Clip)
            {
                StartClip();
            }
        }
    }

    private static Avatar AvatarOf(GameObject model)
    {
        string path = AssetDatabase.GetAssetPath(model);
        foreach (UnityEngine.Object asset in AssetDatabase.LoadAllAssetsAtPath(path))
        {
            if (asset is Avatar avatar && avatar.isHuman)
            {
                return avatar;
            }
        }

        return null;
    }

    private void ResetCharacter()
    {
        StopClip();
        body.Dispose();
        builtSkeleton = null;
        if (instance != null)
        {
            DestroyImmediate(instance);
        }

        instance = null;
        animator = null;
        preview?.Cleanup();
        preview = null;
    }

    // ------------------------------------------------------------ live

    private void Connect()
    {
        Disconnect();
        reading = true;
        int targetPort = port;
        reader = new Thread(() => Read(targetPort)) { IsBackground = true, Name = "LocalSpawn motion link" };
        reader.Start();
    }

    private void Disconnect()
    {
        reading = false;
        reader?.Join(1500);
        reader = null;
        connected = false;
        status = "Not connected";
    }

    private void Read(int targetPort)
    {
        while (reading)
        {
            try
            {
                using (var client = new TcpClient())
                {
                    client.Connect("127.0.0.1", targetPort);
                    client.ReceiveTimeout = 1000;
                    using (NetworkStream stream = client.GetStream())
                    using (var lines = new StreamReader(stream, Encoding.UTF8))
                    {
                        byte[] hello = Encoding.UTF8.GetBytes("{\"type\": \"hello\", \"viewer\": \"unity\"}\n");
                        stream.Write(hello, 0, hello.Length);
                        connected = true;
                        status = "Connected to LocalSpawn";
                        while (reading)
                        {
                            string line;
                            try
                            {
                                line = lines.ReadLine();
                            }
                            catch (IOException)
                            {
                                continue; // the read timed out: check `reading` and wait again
                            }

                            if (line == null)
                            {
                                break;
                            }

                            string type = JsonUtility.FromJson<LocalSpawnMotionPose.Header>(line)?.type;
                            lock (gate)
                            {
                                if (type == "humanoid_skeleton")
                                {
                                    pendingSkeleton = line;
                                }
                                else if (type == "humanoid")
                                {
                                    pendingPose = line;
                                }
                            }
                        }
                    }
                }
            }
            catch (SocketException)
            {
                status = "Waiting for LocalSpawn (Motion tab open?)";
            }
            catch (Exception error) when (error is IOException || error is ArgumentException)
            {
                status = "Link error: " + error.Message;
            }

            connected = false;
            if (reading)
            {
                Thread.Sleep(1000);
            }
        }
    }

    private void Tick()
    {
        double now = EditorApplication.timeSinceStartup;
        float delta = (float)(now - lastTick);
        lastTick = now;
        bool repaint = false;
        if (mode == Mode.Live)
        {
            string skeletonLine, poseLine;
            lock (gate)
            {
                skeletonLine = pendingSkeleton;
                poseLine = pendingPose;
                pendingSkeleton = pendingPose = null;
            }

            if (skeletonLine != null)
            {
                latestSkeleton = skeletonLine;
                builtSkeleton = null;
            }

            // The body lives in the preview's scene: (re)built once both exist, and after a character change.
            if (latestSkeleton != null && preview != null && builtSkeleton != latestSkeleton)
            {
                builtSkeleton = latestSkeleton;
                if (!body.Build(JsonUtility.FromJson<LocalSpawnMotionPose.SkeletonMessage>(latestSkeleton),
                        preview.camera.scene))
                {
                    status = body.Error;
                }
            }

            if (poseLine != null && animator != null
                && body.Apply(JsonUtility.FromJson<LocalSpawnMotionPose.PoseMessage>(poseLine)) && body.Transfer(animator))
            {
                lastPose = now;
                repaint = true;
            }
        }
        else if (mode == Mode.Clip && graph.IsValid() && clip != null)
        {
            if (playing)
            {
                clipTime = Mathf.Repeat(clipTime + delta, Mathf.Max(0.01f, clip.length));
            }

            clipPlayable.SetTime(clipTime);
            graph.Evaluate();
            repaint = true;
        }

        if (repaint || now % 1.0 < delta)
        {
            Repaint();
        }
    }

    // ------------------------------------------------------------ clips

    private void StartClip()
    {
        StopClip();
        if (animator == null || clip == null)
        {
            return;
        }

        graph = PlayableGraph.Create("LocalSpawn Motion Link");
        graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
        clipPlayable = AnimationClipPlayable.Create(graph, clip);
        clipPlayable.SetApplyFootIK(true);
        AnimationPlayableOutput output = AnimationPlayableOutput.Create(graph, "Clip", animator);
        output.SetSourcePlayable(clipPlayable);
        graph.Evaluate();
    }

    private void StopClip()
    {
        if (graph.IsValid())
        {
            graph.Destroy();
        }
    }

    private static AnimationClip NewestCustomClip()
    {
        AnimationClip newest = null;
        DateTime newestTime = DateTime.MinValue;
        foreach (string guid in AssetDatabase.FindAssets("t:AnimationClip", new[] { CustomClipImport.Folder.TrimEnd('/') }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (path.StartsWith(CustomClipImport.AnimalFolder, StringComparison.OrdinalIgnoreCase))
            {
                continue; // an animal's Generic clip doesn't play on a humanoid
            }

            DateTime written = File.GetLastWriteTimeUtc(path);
            foreach (UnityEngine.Object asset in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                if (asset is AnimationClip found && !found.name.StartsWith("__preview__") && written > newestTime)
                {
                    newest = found;
                    newestTime = written;
                }
            }
        }

        return newest;
    }

    // ------------------------------------------------------------ drawing

    private void OnGUI()
    {
        using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
        {
            var newMode = (Mode)GUILayout.Toolbar((int)mode, new[] { "Live", "Clip" }, EditorStyles.toolbarButton,
                GUILayout.Width(110));
            if (newMode != mode)
            {
                mode = newMode;
                if (mode == Mode.Clip)
                {
                    clip = clip != null ? clip : NewestCustomClip();
                    StartClip();
                }
                else
                {
                    StopClip();
                }
            }

            GUILayout.FlexibleSpace();
            if (mode == Mode.Live)
            {
                bool live = EditorApplication.timeSinceStartup - lastPose < 1.0;
                GUILayout.Label(live ? "● live" : status, EditorStyles.miniLabel);
                if (GUILayout.Button(reading ? "Disconnect" : "Connect", EditorStyles.toolbarButton, GUILayout.Width(80)))
                {
                    if (reading)
                    {
                        Disconnect();
                    }
                    else
                    {
                        Connect();
                    }
                }
            }
            else
            {
                if (GUILayout.Button(playing ? "❚❚" : "▶", EditorStyles.toolbarButton, GUILayout.Width(28)))
                {
                    playing = !playing;
                }
            }
        }

        EditorGUI.BeginChangeCheck();
        var newCharacter = (GameObject)EditorGUILayout.ObjectField("Character", character, typeof(GameObject), false);
        if (EditorGUI.EndChangeCheck() && newCharacter != character)
        {
            character = newCharacter;
            ResetCharacter();
        }

        if (mode == Mode.Clip)
        {
            EditorGUI.BeginChangeCheck();
            clip = (AnimationClip)EditorGUILayout.ObjectField("Clip", clip, typeof(AnimationClip), false);
            if (EditorGUI.EndChangeCheck())
            {
                clipTime = 0f;
                StartClip();
            }

            if (clip != null)
            {
                clipTime = EditorGUILayout.Slider(clipTime, 0f, clip.length);
            }
        }
        else
        {
            port = EditorGUILayout.IntField("Port", port);
        }

        Rect area = GUILayoutUtility.GetRect(10, 10, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
        if (character == null)
        {
            EditorGUI.HelpBox(area, "Choose a Humanoid character model or prefab.", MessageType.Info);
            return;
        }

        EnsurePreview();
        if (animator == null || animator.avatar == null || !animator.avatar.isHuman)
        {
            EditorGUI.HelpBox(area, "This character has no Humanoid avatar.", MessageType.Warning);
            return;
        }

        HandleOrbit(area);
        if (Event.current.type == EventType.Repaint)
        {
            preview.BeginPreview(area, GUIStyle.none);
            Bounds bounds = BoundsOf(instance);
            float distance = bounds.extents.magnitude * 3.2f * zoom;
            Quaternion turn = Quaternion.Euler(pitch, yaw, 0f);
            preview.camera.transform.position = bounds.center + turn * (Vector3.back * distance);
            preview.camera.transform.rotation = turn;
            preview.camera.clearFlags = CameraClearFlags.SolidColor;
            preview.camera.backgroundColor = new Color(0.16f, 0.17f, 0.19f);
            preview.Render(true);
            preview.EndAndDrawPreview(area);
        }
    }

    private void HandleOrbit(Rect area)
    {
        Event e = Event.current;
        if (!area.Contains(e.mousePosition))
        {
            return;
        }

        if (e.type == EventType.MouseDrag)
        {
            yaw += e.delta.x * 0.6f;
            pitch = Mathf.Clamp(pitch + e.delta.y * 0.4f, -30f, 70f);
            e.Use();
            Repaint();
        }
        else if (e.type == EventType.ScrollWheel)
        {
            zoom = Mathf.Clamp(zoom * (1f + e.delta.y * 0.05f), 0.3f, 3f);
            e.Use();
            Repaint();
        }
    }

    private static Bounds BoundsOf(GameObject root)
    {
        var bounds = new Bounds(root.transform.position + Vector3.up, Vector3.one);
        bool first = true;
        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>())
        {
            if (first)
            {
                bounds = renderer.bounds;
                first = false;
            }
            else
            {
                bounds.Encapsulate(renderer.bounds);
            }
        }

        return bounds;
    }
}
