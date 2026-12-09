using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>A <see cref="SurfaceNameAttribute"/> field as a list of the surfaces there are: typed by hand, a typo or a wrong
/// capital ("Realistic brown") silently meant as made (World Tools review 2026-12-09, 10). A name no longer made is kept
/// in the list, not lost.</summary>
[CustomPropertyDrawer(typeof(SurfaceNameAttribute))]
public sealed class SurfaceNameDrawer : PropertyDrawer
{
    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        if (property.propertyType != SerializedPropertyType.String)
        {
            EditorGUI.PropertyField(position, property, label);
            return;
        }

        string[] known = PropSurfaces.Known;
        if (((SurfaceNameAttribute)attribute).FromBiome)
        {
            known = known.Append(PropSurfaces.FromBiome).ToArray();
        }

        string value = string.IsNullOrEmpty(property.stringValue) ? PropSurfaces.AsMade : property.stringValue;
        string[] options = System.Array.IndexOf(known, value) >= 0 ? known : known.Append(value).ToArray();
        using (var scope = new EditorGUI.PropertyScope(position, label, property))
        {
            // A change check, not picked != current: several selected show the first one's value, and picking that one
            // for them all must still set it.
            EditorGUI.BeginChangeCheck();
            int picked = EditorGUI.Popup(position, scope.content, System.Array.IndexOf(options, value),
                                         options.Select(o => new GUIContent(o)).ToArray());
            if (EditorGUI.EndChangeCheck())
            {
                property.stringValue = options[picked] == PropSurfaces.AsMade ? "" : options[picked];
            }
        }
    }
}
