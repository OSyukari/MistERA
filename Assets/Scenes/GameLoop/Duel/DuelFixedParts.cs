using UnityEngine;

// Each nested panel owns its references, including when shared by multiple canvases.
[DisallowMultipleComponent]
public sealed class DuelFixedParts : MonoBehaviour
{
    [System.Serializable]
    public struct Part
    {
        public string id;
        public GameObject root;
    }

    [SerializeField] private Part[] parts;
    public System.Collections.Generic.IReadOnlyList<Part> Parts => parts;
}
