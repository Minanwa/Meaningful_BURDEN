using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(ShiftMenu))]
public sealed class ShiftMenuEditor : Editor
{
    [MenuItem("Tools/UI Screens")]
    private static void ShowScreens()
    {
        var menu = Object.FindAnyObjectByType<ShiftMenu>(FindObjectsInactive.Include);
        if (!menu)
        {
            Debug.LogWarning("Open the scene containing ShiftMenu first.");
            return;
        }
        Selection.activeGameObject = menu.gameObject;
        Frame((RectTransform)menu.transform, true);
    }

    private static void Frame(RectTransform rect, bool all = false)
    {
        var view = SceneView.lastActiveSceneView ?? EditorWindow.GetWindow<SceneView>();
        view.in2DMode = true;
        var bounds = new Bounds(rect.TransformPoint(rect.rect.center), Vector3.zero);
        var corners = new Vector3[4];
        foreach (var screen in all ? rect.GetComponentsInChildren<RectTransform>(true) : new[] { rect })
        {
            screen.GetWorldCorners(corners);
            foreach (var corner in corners)
                bounds.Encapsulate(corner);
        }
        view.Frame(bounds, false);
    }

    private T Reference<T>(string path) where T : Object =>
        (T)serializedObject.FindProperty(path).objectReferenceValue;

    private void SetVisible(string path, bool visible)
    {
        var obj = Reference<Object>(path);
        if (!obj)
            return;
        Undo.RecordObject(obj, "Change UI preview");
        if (obj is GameObject screen)
            screen.SetActive(visible);
        else if (obj is Behaviour label)
            label.enabled = visible;
    }

    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
        {
            EditorGUILayout.LabelField("Scene view", EditorStyles.boldLabel);
            if (GUILayout.Button("Frame all screens"))
                Frame((RectTransform)((ShiftMenu)target).transform, true);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Summary")) Frame(Reference<GameObject>("summary").GetComponent<RectTransform>());
                if (GUILayout.Button("Gameplay")) Frame((RectTransform)((ShiftMenu)target).transform);
                if (GUILayout.Button("Payment")) Frame(Reference<GameObject>("payment").GetComponent<RectTransform>());
            }

            EditorGUILayout.LabelField("Summary preview", EditorStyles.boldLabel);
            int summary = GUILayout.SelectionGrid(-1, new[] { "Complete", "Extended", "Victory", "Defeat" }, 2);
            if (summary >= 0)
            {
                SetVisible("completed", summary < 2);
                SetVisible("shiftHeading.label", summary == 0);
                SetVisible("continueHint", summary == 0);
                SetVisible("extendedHeading", summary == 1);
                SetVisible("extensionHint.label", summary == 1);
                SetVisible("victory", summary == 2);
                SetVisible("defeat", summary == 3);
                SetVisible("replay", summary >= 2);
            }

            EditorGUILayout.LabelField("Payment preview", EditorStyles.boldLabel);
            int payment = GUILayout.SelectionGrid(-1, new[] {
                "Upgrades", "No funds", "Due today", "Final payment",
                "Details", "Extension details", "Final period" }, 2);
            if (payment >= 0)
            {
                bool due = payment == 2 || payment == 3;
                SetVisible("paymentHeading", !due);
                SetVisible("paymentDueHeading", due);
                SetVisible("upgradePanel", payment < 4);
                SetVisible("detailsPanel", payment >= 4);
                SetVisible("payDebt.caption", payment != 1);
                SetVisible("payDebt.amount.label", payment != 1);
                SetVisible("payDebt.empty", payment == 1);
                SetVisible("nextShift", !due);
                SetVisible("paymentRequiredHint", payment == 2);
                SetVisible("finalPaymentHint", payment == 3);
                SetVisible("nextTarget.label", payment == 4);
                SetVisible("nextTargetAmount.label", payment == 4);
                SetVisible("extensionNote.label", payment == 5);
                SetVisible("finalPeriod", payment == 6);
            }
        }
        EditorGUILayout.Space();
        DrawDefaultInspector();
    }
}
