using DwarfSimulator.Player.Interactor;
using UnityEditor;
using UnityEngine;

namespace DwarfSimulator.Player.Editor
{
    public static class DraggableMenu
    {
        private const string MenuPath = "DwarfSimulator/Interaction/Make Selection Draggable";

        [MenuItem(MenuPath)]
        public static void MakeDraggable()
        {
            foreach (GameObject target in Selection.gameObjects)
            {
                if (target.GetComponent<Draggable>() != null)
                    continue;
                Undo.AddComponent<Draggable>(target);
                EditorUtility.SetDirty(target);
            }
        }

        [MenuItem(MenuPath, true)]
        private static bool ValidateMakeDraggable() => Selection.gameObjects.Length > 0;
    }
}
