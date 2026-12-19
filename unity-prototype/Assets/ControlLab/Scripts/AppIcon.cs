using UnityEngine;
using UnityEngine.UIElements;

namespace ControlLab.UnityPrototype
{
    internal static class AppIcon
    {
        public static VisualElement Create(string name)
        {
            var texture = Resources.Load<Texture2D>("ControlLabIcon");
            // Script-only previews can still use a Player built before the icon was added.
            if (texture == null)
                return new Label("C") { name = name, pickingMode = PickingMode.Ignore };

            return new Image
            {
                name = name,
                image = texture,
                pickingMode = PickingMode.Ignore,
                style = { backgroundColor = Color.clear }
            };
        }
    }
}
