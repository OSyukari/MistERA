using System.Collections.Generic;
using UnityEngine;

// Fixed controls are authored on each canvas. IDs stay stable when designers
// rename or move buttons in the hierarchy.
[DisallowMultipleComponent]
public sealed class DuelCanvasControls : MonoBehaviour
{
    [System.Serializable]
    public struct Binding
    {
        public string id;
        public scr_SelectableText button;
        [Tooltip("Insert generated rows in this layout immediately before this button.")]
        public bool insertRowsBefore;
    }

    [SerializeField] private Binding[] controls;
    [SerializeField] private TMPro.TMP_InputField copyName;
    public TMPro.TMP_InputField CopyName => copyName;

    public void SetCopyName(string name)
    {
        copyName.DeactivateInputField();
        // TMP includes the current input module's composition even before this
        // field has focus. Only the selected field should display pending input.
        var events = UnityEngine.EventSystems.EventSystem.current;
        var module = events != null ? events.currentInputModule : null;
        string pending = module != null ? module.input.compositionString : Input.compositionString;
        copyName.onSelect.RemoveListener(BeginCopyEdit);
        copyName.readOnly = !string.IsNullOrEmpty(pending);
        if (copyName.readOnly) copyName.onSelect.AddListener(BeginCopyEdit);
        copyName.text = name;
    }

    private void BeginCopyEdit(string _)
    {
        copyName.readOnly = false;
        copyName.onSelect.RemoveListener(BeginCopyEdit);
    }

    readonly Dictionary<string, GameObject> parts = new Dictionary<string, GameObject>();
    readonly HashSet<Transform> partRoots = new HashSet<Transform>();
    public GameObject Part(string id) => parts[id];
    public IReadOnlyList<Binding> Controls => controls;

    readonly Dictionary<string, scr_SelectableText> buttons = new Dictionary<string, scr_SelectableText>();
    readonly Dictionary<Transform, Transform> insertBefore = new Dictionary<Transform, Transform>();

    public void Initialize()
    {
        foreach (var panel in GetComponentsInChildren<DuelFixedParts>(true))
            foreach (var part in panel.Parts)
            {
                parts.Add(part.id, part.root);
                // A designer may expose a control in prefab mode. Start each runtime
                // binding hidden until its owning panel supplies the current state.
                part.root.SetActive(false);
                if (!part.root.TryGetComponent<DuelFixedParts>(out _))
                    partRoots.Add(part.root.transform);
                if (part.root.TryGetComponent<scr_SelectableText>(out var action))
                    buttons.Add(part.id, action);
            }
        foreach (var binding in controls)
        {
            var button = binding.button;
            buttons.Add(binding.id, button);
            if (binding.insertRowsBefore)
                insertBefore.Add(button.transform.parent, button.transform);
            button.gameObject.SetActive(false);
        }
    }

    public scr_SelectableText this[string id] => buttons[id];

    public void IndexZones(Dictionary<string, Transform> zones)
    {
        Index(transform);

        void Index(Transform node)
        {
            // Embedded card faces have their own Header and Footer, independent of the canvas.
            if (partRoots.Contains(node) || node.TryGetComponent<DuelCardView>(out _)) return;
            if (node is RectTransform && !node.TryGetComponent<scr_SelectableText>(out _))
                zones[node.name] = node;
            for (int i = 0; i < node.childCount; i++) Index(node.GetChild(i));
        }
    }

    public void PrepareBuilderLayout()
    {
        foreach (var dropdown in GetComponentsInChildren<TMPro.TMP_Dropdown>(true))
            dropdown.template.gameObject.SetActive(false);

        var goals = Part("GoalEditor");
        foreach (Transform child in transform) Prepare(child);

        void Prepare(Transform node)
        {
            // Bindings own their visibility. Leave the internals of compound controls alone.
            if (partRoots.Contains(node) || node.TryGetComponent<scr_SelectableText>(out _) ||
                node.TryGetComponent<DuelCardView>(out _)) return;

            // The embedded card's palette is a set of full-size color samples beside View.
            if (node.name == "Palette")
            {
                node.gameObject.SetActive(false);
                return;
            }

            // Open structural rows even inside closed menus. Their parent controls visibility.
            bool closed = node.gameObject == goals || node.name is
                "NamePane" or "LibraryFilterOverlay" or "FilterOverlay" or "CardInfo" or
                "ComboCalculator" or "HandCalculatorPane" or "HandPool" or "CategoryControls" or
                "BuilderDetails" or "CardSignature" or "SignatureTitle" or "CardCopyActions" or
                "InfoPane" or "EditorPage" or "TestHandPage" or "HandHeader" or "DeckHeader" or
                "BuilderDisplay" or "BuilderSwitch" or "BuilderDetailsPane" or "SeriesEmpty";
            node.gameObject.SetActive(!closed);
            if (node.name == "CardInfo" || node.TryGetComponent<TMPro.TMP_InputField>(out _) ||
                node.TryGetComponent<TMPro.TMP_Dropdown>(out _)) return;
            foreach (Transform child in node) Prepare(child);
        }
    }

    public void PlaceRow(Transform row)
    {
        row.SetAsLastSibling();
        if (insertBefore.TryGetValue(row.parent, out var next))
            row.SetSiblingIndex(next.GetSiblingIndex());
    }
}
