using System;
using System.Collections.Generic;
using UnityEngine;

namespace Niko.Character
{
    public enum NikoWardrobeSlot
    {
        Top = 0,
        Bottom = 1,
        Shoes = 2,
        Cape = 3,
    }

    [Serializable]
    public sealed class NikoWardrobeItem
    {
        public string id;
        public string label;
        public NikoWardrobeSlot slot;
        public GameObject prefab;
        public Color primarySwatch = Color.white;
        public Color accentSwatch = Color.white;
    }

    /// <summary>
    /// Native ScriptableObject catalog of modular clothing prefabs for Niko.
    /// Developers can add new clothing slots/prefabs directly in the Unity Inspector.
    /// </summary>
    [CreateAssetMenu(fileName = "NikoWardrobeCatalog", menuName = "Niko/Wardrobe Catalog")]
    public sealed class NikoWardrobeCatalog : ScriptableObject
    {
        [Header("Default Outfit Item IDs")]
        public string defaultTopId = "adventurer-tunic";
        public string defaultBottomId = "explorer-shorts";
        public string defaultShoesId = "explorer-boots";
        public string defaultCapeId = "wanderer-cape";

        [Header("Available Wardrobe Items")]
        public List<NikoWardrobeItem> items = new();

        public string GetDefaultItemId(NikoWardrobeSlot slot)
        {
            switch (slot)
            {
                case NikoWardrobeSlot.Top: return defaultTopId;
                case NikoWardrobeSlot.Bottom: return defaultBottomId;
                case NikoWardrobeSlot.Shoes: return defaultShoesId;
                case NikoWardrobeSlot.Cape: return defaultCapeId;
                default: return null;
            }
        }

        public NikoWardrobeItem FindItem(NikoWardrobeSlot slot, string itemId)
        {
            if (string.IsNullOrEmpty(itemId) || items == null)
            {
                return null;
            }

            for (int i = 0; i < items.Count; i++)
            {
                NikoWardrobeItem item = items[i];
                if (item != null && item.slot == slot && item.id == itemId)
                {
                    return item;
                }
            }

            return null;
        }
    }
}
