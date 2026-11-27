using Klak.Spout;
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(SpoutResolutionController))]
public class SpoutResolutionControllerEditor : Editor
{
    private static readonly (string label, int width, int height)[] Presets =
    {
        ("3840 × 1080 (32:9)", 3840, 1080),
        ("1920 × 1080 (16:9)", 1920, 1080),
        ("5760 × 1080 (16:3)", 5760, 1080),
        ("3840 × 2160 (4K)", 3840, 2160),
    };

    private static readonly string[] AaLabels = { "Desactivado (1x)", "2x MSAA", "4x MSAA", "8x MSAA" };
    private static readonly int[] AaValues = { 1, 2, 4, 8 };

    private SerializedProperty _widthProp;
    private SerializedProperty _heightProp;
    private SerializedProperty _aaProp;
    private SerializedProperty _syncAspectProp;
    private SerializedProperty _showPreviewProp;

    void OnEnable()
    {
        _widthProp = serializedObject.FindProperty("width");
        _heightProp = serializedObject.FindProperty("height");
        _aaProp = serializedObject.FindProperty("antiAliasing");
        _syncAspectProp = serializedObject.FindProperty("sincronizarAspectoCamara");
        _showPreviewProp = serializedObject.FindProperty("mostrarPreviewEnPantalla");
    }

    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        var controller = (SpoutResolutionController)target;
        var sender = controller.GetComponent<SpoutSender>();

        string streamName = sender != null ? sender.spoutName : "(sin SpoutSender)";
        float aspect = controller.Height > 0 ? (float)controller.Width / controller.Height : 0f;

        EditorGUILayout.HelpBox(
            $"Stream Spout: {streamName}\n" +
            $"Resolución de salida: {controller.Width} × {controller.Height} (aspecto {aspect:0.00}:1)\n" +
            $"Modo de captura: Texture (independiente del tamaño de ventana)",
            MessageType.Info);

        EditorGUILayout.Space(4);
        EditorGUILayout.LabelField("Presets rápidos", EditorStyles.boldLabel);

        DrawPresetGrid(controller);

        EditorGUILayout.Space(6);
        EditorGUILayout.LabelField("Resolución personalizada", EditorStyles.boldLabel);

        EditorGUI.BeginChangeCheck();
        EditorGUILayout.PropertyField(_widthProp, new GUIContent("Ancho (px)"));
        EditorGUILayout.PropertyField(_heightProp, new GUIContent("Alto (px)"));

        int currentAaIdx = System.Array.IndexOf(AaValues, _aaProp.intValue);
        if (currentAaIdx < 0) currentAaIdx = 0;
        int nextAaIdx = EditorGUILayout.Popup(new GUIContent("Anti-Aliasing"), currentAaIdx, AaLabels);
        if (nextAaIdx != currentAaIdx)
            _aaProp.intValue = AaValues[nextAaIdx];

        EditorGUILayout.Space(4);
        EditorGUILayout.LabelField("Cámara y Preview", EditorStyles.boldLabel);
        EditorGUILayout.PropertyField(_syncAspectProp, new GUIContent("Sincronizar Aspect Ratio"));
        EditorGUILayout.PropertyField(_showPreviewProp, new GUIContent("Mostrar preview en pantalla"));

        bool changed = EditorGUI.EndChangeCheck();
        if (changed)
        {
            _widthProp.intValue = Mathf.Max(16, _widthProp.intValue);
            _heightProp.intValue = Mathf.Max(16, _heightProp.intValue);
            serializedObject.ApplyModifiedProperties();
            controller.ApplySettings();
        }
        else
        {
            serializedObject.ApplyModifiedProperties();
        }

        EditorGUILayout.Space(6);
        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Aplicar ahora", GUILayout.Height(26)))
        {
            controller.ApplySettings();
        }
        if (GUILayout.Button("Abrir Ventana Spout", GUILayout.Height(26)))
        {
            SpoutResolutionWindow.Open();
        }
        EditorGUILayout.EndHorizontal();
    }

    private void DrawPresetGrid(SpoutResolutionController controller)
    {
        for (int i = 0; i < Presets.Length; i += 2)
        {
            EditorGUILayout.BeginHorizontal();
            DrawPresetButton(controller, Presets[i]);
            if (i + 1 < Presets.Length)
                DrawPresetButton(controller, Presets[i + 1]);
            EditorGUILayout.EndHorizontal();
        }
    }

    private void DrawPresetButton(SpoutResolutionController controller, (string label, int width, int height) preset)
    {
        bool isCurrent = controller.Width == preset.width && controller.Height == preset.height;
        Color prevColor = GUI.backgroundColor;
        if (isCurrent) GUI.backgroundColor = new Color(0.55f, 0.85f, 1f);

        if (GUILayout.Button(preset.label, GUILayout.Height(24)))
        {
            Undo.RecordObject(controller, "Cambiar resolución Spout");
            controller.SetResolution(preset.width, preset.height);
            EditorUtility.SetDirty(controller);
            serializedObject.Update();
        }

        GUI.backgroundColor = prevColor;
    }
}

public class SpoutResolutionWindow : EditorWindow
{
    private static readonly (string label, int width, int height)[] Presets =
    {
        ("3840 × 1080 (32:9)", 3840, 1080),
        ("1920 × 1080 (16:9)", 1920, 1080),
        ("5760 × 1080 (16:3)", 5760, 1080),
        ("3840 × 2160 (4K)", 3840, 2160),
    };

    private Vector2 _scroll;

    [MenuItem("Tools/Spout/Configurar Resolución Spout")]
    public static void Open()
    {
        var win = GetWindow<SpoutResolutionWindow>("Resolución Spout");
        win.minSize = new Vector2(360f, 260f);
        win.Show();
    }

    void OnGUI()
    {
        EditorGUILayout.Space(6);
        EditorGUILayout.LabelField("Control de Resolución Spout", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "Configurá la resolución de salida de cada SpoutSender en la escena actual sin depender del tamaño de la ventana.",
            MessageType.Info);

        var senders = FindObjectsByType<SpoutSender>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        if (senders == null || senders.Length == 0)
        {
            EditorGUILayout.HelpBox("No se encontraron componentes SpoutSender en la escena actual.", MessageType.Warning);
            return;
        }

        _scroll = EditorGUILayout.BeginScrollView(_scroll);

        foreach (var sender in senders)
        {
            if (sender == null) continue;

            EditorGUILayout.BeginVertical("box");
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField($"Spout: {sender.spoutName} ({sender.gameObject.name})", EditorStyles.boldLabel);
            if (GUILayout.Button("Seleccionar", GUILayout.Width(85)))
                Selection.activeGameObject = sender.gameObject;
            EditorGUILayout.EndHorizontal();

            var controller = sender.GetComponent<SpoutResolutionController>();
            if (controller == null)
            {
                EditorGUILayout.LabelField($"Modo actual: {sender.captureMethod}");
                if (GUILayout.Button("Agregar Controlador de Resolución (3840 × 1080)", GUILayout.Height(26)))
                {
                    Undo.AddComponent<SpoutResolutionController>(sender.gameObject);
                }
            }
            else
            {
                DrawControllerControls(controller);
            }

            EditorGUILayout.EndVertical();
            EditorGUILayout.Space(4);
        }

        EditorGUILayout.EndScrollView();
    }

    private static void DrawControllerControls(SpoutResolutionController controller)
    {
        int newW = EditorGUILayout.IntField("Ancho (px)", controller.Width);
        int newH = EditorGUILayout.IntField("Alto (px)", controller.Height);
        bool showPreview = EditorGUILayout.Toggle("Preview en pantalla", controller.MostrarPreviewEnPantalla);

        if (newW != controller.Width || newH != controller.Height)
        {
            Undo.RecordObject(controller, "Cambiar resolución Spout");
            controller.SetResolution(newW, newH);
            EditorUtility.SetDirty(controller);
        }

        if (showPreview != controller.MostrarPreviewEnPantalla)
        {
            Undo.RecordObject(controller, "Cambiar preview Spout");
            controller.MostrarPreviewEnPantalla = showPreview;
            EditorUtility.SetDirty(controller);
        }

        EditorGUILayout.Space(4);
        EditorGUILayout.BeginHorizontal();
        for (int i = 0; i < Presets.Length; i++)
        {
            var preset = Presets[i];
            bool active = controller.Width == preset.width && controller.Height == preset.height;
            Color prev = GUI.backgroundColor;
            if (active) GUI.backgroundColor = new Color(0.55f, 0.85f, 1f);

            if (GUILayout.Button($"{preset.width}×{preset.height}"))
            {
                Undo.RecordObject(controller, "Cambiar preset Spout");
                controller.SetResolution(preset.width, preset.height);
                EditorUtility.SetDirty(controller);
            }

            GUI.backgroundColor = prev;
        }
        EditorGUILayout.EndHorizontal();
    }
}
