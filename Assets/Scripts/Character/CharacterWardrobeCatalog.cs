using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtherealStar.Character
{
    public enum WardrobeSlot
    {
        Top = 0,
        Bottom = 1,
        Shoes = 2,
        Cape = 3,
    }

    [Serializable]
    public sealed class WardrobeItem
    {
        public string id;
        public string label;
        public WardrobeSlot slot;
        public GameObject prefab;
        public Color primarySwatch = Color.white;
        public Color accentSwatch = Color.white;
    }

    /// <summary>
    /// Native ScriptableObject catalog of modular clothing prefabs for Niko.
    /// Developers can add new clothing slots/prefabs directly in the Unity Inspector.
    /// </summary>
    [CreateAssetMenu(fileName = "CharacterWardrobeCatalog", menuName = "Ethereal Star/Character/Wardrobe Catalog")]
    public sealed class CharacterWardrobeCatalog : ScriptableObject
    {
        [Header("Default Outfit Item IDs")]
        public string defaultTopId = "adventurer-tunic";
        public string defaultBottomId = "explorer-shorts";
        public string defaultShoesId = "explorer-boots";
        public string defaultCapeId = "wanderer-cape";

        [Header("Available Wardrobe Items")]
        public List<WardrobeItem> items = new();

        public string GetDefaultItemId(WardrobeSlot slot)
        {
            switch (slot)
            {
                case WardrobeSlot.Top: return defaultTopId;
                case WardrobeSlot.Bottom: return defaultBottomId;
                case WardrobeSlot.Shoes: return defaultShoesId;
                case WardrobeSlot.Cape: return defaultCapeId;
                default: return null;
            }
        }

        public WardrobeItem FindItem(WardrobeSlot slot, string itemId)
        {
            if (string.IsNullOrEmpty(itemId) || items == null)
            {
                return null;
            }

            for (int i = 0; i < items.Count; i++)
            {
                WardrobeItem item = items[i];
                if (item != null && item.slot == slot && item.id == itemId)
                {
                    return item;
                }
            }

            return null;
        }
    }
}
