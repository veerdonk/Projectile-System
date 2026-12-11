using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace Veerdonk.ProjectileSystem
{
    /// <summary>Inspector for <see cref="RecipeAsset"/>: base stats and six stage-filtered modifier lists.</summary>
    [CustomEditor(typeof(RecipeAsset))]
    public sealed class RecipeAssetEditor : UnityEditor.Editor
    {
        SerializedProperty id;
        SerializedProperty speed;
        SerializedProperty radius;
        SerializedProperty lifetimeSeconds;
        SerializedProperty beamPulseSeconds;
        SerializedProperty maxRange;
        SerializedProperty delivery;
        SerializedProperty gravity;
        SerializedProperty damage;
        SerializedProperty criticalChance;
        SerializedProperty manaCost;
        SerializedProperty effectRadius;
        SerializedProperty presentationId;
        SerializedProperty multicastGenerations;
        SerializedProperty multiplyGenerations;

        ReorderableList onSpawn;
        ReorderableList onTravel;
        ReorderableList onTick;
        ReorderableList onInterval;
        ReorderableList onHit;
        ReorderableList onExpire;

        /// <summary><see cref="IModifier"/> types whose <see cref="ModifierStageAttribute"/> includes <paramref name="stage"/>.</summary>
        public static Type[] ModifiersFor(RecipeStage stage)
        {
            var result = new List<Type>();
            foreach (Type type in ConcreteImplementations<IModifier>())
            {
                ModifierStageAttribute attribute = type.GetCustomAttribute<ModifierStageAttribute>();
                if (attribute == null)
                    continue;
                if ((attribute.Stages & stage) == 0)
                    continue;
                result.Add(type);
            }

            return result.ToArray();
        }

        /// <summary>Shipped procedural <see cref="IMultiplyPattern"/> implementations. <see cref="GridMultiplyPattern"/> is omitted; assets supply that.</summary>
        public static Type[] Patterns()
        {
            Type[] all = ConcreteImplementations<IMultiplyPattern>();
            var result = new List<Type>(all.Length);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] == typeof(GridMultiplyPattern))
                    continue;
                result.Add(all[i]);
            }

            return result.ToArray();
        }

        /// <summary>One procedural type, or one <see cref="MultiplyPatternAsset"/> whose layout is copied onto <see cref="GridMultiplyPattern"/>.</summary>
        public readonly struct PatternOption
        {
            public PatternOption(Type type, MultiplyPatternAsset asset)
            {
                Type = type;
                Asset = asset;
            }

            public Type Type { get; }
            public MultiplyPatternAsset Asset { get; }

            public string Label =>
                Asset != null ? Asset.name : ObjectNames.NicifyVariableName(Type.Name);
        }

        /// <summary><see cref="Patterns"/>, then every <see cref="MultiplyPatternAsset"/> in the project, by name.</summary>
        public static PatternOption[] PatternOptions()
        {
            Type[] types = Patterns();
            MultiplyPatternAsset[] assets = FindPatternAssets();
            var options = new PatternOption[types.Length + assets.Length];
            for (int i = 0; i < types.Length; i++)
                options[i] = new PatternOption(types[i], null);
            for (int i = 0; i < assets.Length; i++)
                options[types.Length + i] = new PatternOption(null, assets[i]);
            return options;
        }

        /// <summary>
        /// Index into <see cref="PatternOptions"/>. Procedural types keep the <see cref="Patterns"/> indexes.
        /// A grid that matches an asset selects that asset. An unmatched grid returns -1.
        /// Null and unknown values are <see cref="SquarePattern"/>.
        /// </summary>
        public static int PatternOptionIndex(object currentValue)
        {
            return PatternOptionIndex(PatternOptions(), currentValue);
        }

        static int PatternOptionIndex(PatternOption[] options, object currentValue)
        {
            int square = 0;
            for (int i = 0; i < options.Length; i++)
            {
                if (options[i].Type == typeof(SquarePattern))
                {
                    square = i;
                    break;
                }
            }

            if (currentValue == null)
                return square;

            if (currentValue is GridMultiplyPattern grid)
            {
                for (int i = 0; i < options.Length; i++)
                {
                    MultiplyPatternAsset asset = options[i].Asset;
                    if (asset != null && asset.ToPattern().HasSameLayout(grid))
                        return i;
                }

                return -1;
            }

            Type type = currentValue.GetType();
            for (int i = 0; i < options.Length; i++)
            {
                if (options[i].Type == type)
                    return i;
            }

            return square;
        }

        /// <summary>
        /// Writes a procedural pattern, or a field copy of a <see cref="MultiplyPatternAsset"/>, onto a SerializeReference field.
        /// Indexes follow <see cref="PatternOptions"/>.
        /// </summary>
        public static void AssignPatternOption(SerializedProperty property, int index)
        {
            if (property == null)
                throw new ArgumentNullException(nameof(property));

            PatternOption[] options = PatternOptions();
            if (index < 0 || index >= options.Length)
                throw new ArgumentOutOfRangeException(nameof(index));

            AssignPatternOption(property, options[index]);
        }

        static void AssignPatternOption(SerializedProperty property, PatternOption option)
        {
            property.managedReferenceValue = option.Asset != null
                ? option.Asset.ToPattern()
                : Activator.CreateInstance(option.Type);
        }

        /// <summary>Shipped procedural <see cref="IMulticastPattern"/> implementations. <see cref="GridMulticastPattern"/> is omitted; assets supply that.</summary>
        public static Type[] MulticastPatterns()
        {
            Type[] all = ConcreteImplementations<IMulticastPattern>();
            var result = new List<Type>(all.Length);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] == typeof(GridMulticastPattern))
                    continue;
                result.Add(all[i]);
            }

            return result.ToArray();
        }

        /// <summary><see cref="MulticastPatterns"/>, then every <see cref="MultiplyPatternAsset"/> in the project, by name.</summary>
        public static PatternOption[] MulticastPatternOptions()
        {
            Type[] types = MulticastPatterns();
            MultiplyPatternAsset[] assets = FindPatternAssets();
            var options = new PatternOption[types.Length + assets.Length];
            for (int i = 0; i < types.Length; i++)
                options[i] = new PatternOption(types[i], null);
            for (int i = 0; i < assets.Length; i++)
                options[types.Length + i] = new PatternOption(null, assets[i]);
            return options;
        }

        /// <summary>
        /// Index into <see cref="MulticastPatternOptions"/>. A grid whose layout matches an asset selects that asset.
        /// An unmatched grid returns -1. Null and unknown values are <see cref="RandomConePattern"/>.
        /// </summary>
        public static int MulticastPatternOptionIndex(object currentValue)
        {
            return MulticastPatternOptionIndex(MulticastPatternOptions(), currentValue);
        }

        static int MulticastPatternOptionIndex(PatternOption[] options, object currentValue)
        {
            int cone = 0;
            for (int i = 0; i < options.Length; i++)
            {
                if (options[i].Type == typeof(RandomConePattern))
                {
                    cone = i;
                    break;
                }
            }

            if (currentValue == null)
                return cone;

            if (currentValue is GridMulticastPattern grid)
            {
                for (int i = 0; i < options.Length; i++)
                {
                    MultiplyPatternAsset asset = options[i].Asset;
                    if (asset != null && asset.ToPattern().HasSameLayout(grid.Grid))
                        return i;
                }

                return -1;
            }

            Type type = currentValue.GetType();
            for (int i = 0; i < options.Length; i++)
            {
                if (options[i].Type == type)
                    return i;
            }

            return cone;
        }

        /// <summary>
        /// Writes a procedural Multicast pattern, or a <see cref="GridMulticastPattern"/> holding a field copy of a
        /// <see cref="MultiplyPatternAsset"/>, onto a SerializeReference field. Indexes follow
        /// <see cref="MulticastPatternOptions"/>. A grid keeps the Spread of the grid it replaces.
        /// </summary>
        public static void AssignMulticastPatternOption(SerializedProperty property, int index)
        {
            if (property == null)
                throw new ArgumentNullException(nameof(property));

            PatternOption[] options = MulticastPatternOptions();
            if (index < 0 || index >= options.Length)
                throw new ArgumentOutOfRangeException(nameof(index));

            AssignMulticastPatternOption(property, options[index]);
        }

        static void AssignMulticastPatternOption(SerializedProperty property, PatternOption option)
        {
            if (option.Asset == null)
            {
                property.managedReferenceValue = Activator.CreateInstance(option.Type);
                return;
            }

            float spread = property.managedReferenceValue is GridMulticastPattern current
                ? current.Spread
                : GridMulticastPattern.DefaultSpreadDegrees;
            property.managedReferenceValue = new GridMulticastPattern(option.Asset.ToPattern(), spread);
        }

        static MultiplyPatternAsset[] FindPatternAssets()
        {
            string[] guids = AssetDatabase.FindAssets("t:MultiplyPatternAsset");
            var assets = new List<MultiplyPatternAsset>(guids.Length);
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                MultiplyPatternAsset asset = AssetDatabase.LoadAssetAtPath<MultiplyPatternAsset>(path);
                if (asset != null)
                    assets.Add(asset);
            }

            assets.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            return assets.ToArray();
        }

        /// <summary>
        /// Authorable <see cref="IStatusEffect"/> implementations. A class with no public parameterless constructor is left out,
        /// because a pick is made with <see cref="Activator.CreateInstance(Type)"/>.
        /// </summary>
        public static Type[] StatusEffects()
        {
            return ConcreteImplementations<IStatusEffect>();
        }

        static Type[] ConcreteImplementations<T>()
        {
            var result = new List<Type>();
            foreach (Type type in TypeCache.GetTypesDerivedFrom<T>())
            {
                if (type.IsAbstract || type.IsInterface || type.IsGenericTypeDefinition)
                    continue;
                if (!type.IsValueType && type.GetConstructor(Type.EmptyTypes) == null)
                    continue;
                result.Add(type);
            }

            result.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
            return result.ToArray();
        }

        void OnEnable()
        {
            id = serializedObject.FindProperty("id");
            delivery = serializedObject.FindProperty("delivery");
            speed = serializedObject.FindProperty("speed");
            radius = serializedObject.FindProperty("radius");
            lifetimeSeconds = serializedObject.FindProperty("lifetimeSeconds");
            beamPulseSeconds = serializedObject.FindProperty("beamPulseSeconds");
            maxRange = serializedObject.FindProperty("maxRange");
            gravity = serializedObject.FindProperty("gravity");
            damage = serializedObject.FindProperty("damage");
            criticalChance = serializedObject.FindProperty("criticalChance");
            manaCost = serializedObject.FindProperty("manaCost");
            effectRadius = serializedObject.FindProperty("effectRadius");
            presentationId = serializedObject.FindProperty("presentationId");
            multicastGenerations = serializedObject.FindProperty("multicastGenerations");
            multiplyGenerations = serializedObject.FindProperty("multiplyGenerations");

            onSpawn = CreateList("onSpawn", "On Spawn", RecipeStage.OnSpawn);
            onTravel = CreateList("onTravel", "On Travel", RecipeStage.OnTravel);
            onTick = CreateList("onTick", "On Tick", RecipeStage.OnTick);
            onInterval = CreateList("onInterval", "On Interval", RecipeStage.OnInterval);
            onHit = CreateList("onHit", "On Hit", RecipeStage.OnHit);
            onExpire = CreateList("onExpire", "On Expire", RecipeStage.OnExpire);
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            DrawStats();
            onSpawn.DoLayoutList();
            onTravel.DoLayoutList();
            onTick.DoLayoutList();
            onInterval.DoLayoutList();
            onHit.DoLayoutList();
            onExpire.DoLayoutList();
            serializedObject.ApplyModifiedProperties();
        }

        void DrawStats()
        {
            EditorGUILayout.PropertyField(id);
            EditorGUILayout.PropertyField(delivery);
            EditorGUILayout.PropertyField(speed);
            EditorGUILayout.PropertyField(radius);
            EditorGUILayout.PropertyField(lifetimeSeconds);
            EditorGUILayout.PropertyField(beamPulseSeconds);
            EditorGUILayout.PropertyField(maxRange);
            EditorGUILayout.PropertyField(gravity);
            EditorGUILayout.PropertyField(damage);
            EditorGUILayout.PropertyField(criticalChance);
            EditorGUILayout.PropertyField(manaCost);
            EditorGUILayout.PropertyField(effectRadius);
            EditorGUILayout.PropertyField(presentationId);
            EditorGUILayout.PropertyField(multicastGenerations);
            EditorGUILayout.PropertyField(multiplyGenerations);
        }

        ReorderableList CreateList(string propertyName, string header, RecipeStage stage)
        {
            SerializedProperty property = serializedObject.FindProperty(propertyName);
            var list = new ReorderableList(serializedObject, property, true, true, true, true)
            {
                drawHeaderCallback = rect => EditorGUI.LabelField(rect, header),
                elementHeightCallback = index => ElementHeight(property.GetArrayElementAtIndex(index)),
                drawElementCallback = (rect, index, active, focused) =>
                    DrawElement(rect, property.GetArrayElementAtIndex(index)),
                onAddDropdownCallback = (buttonRect, _) => ShowAddMenu(buttonRect, property, stage)
            };
            return list;
        }

        void ShowAddMenu(Rect buttonRect, SerializedProperty listProperty, RecipeStage stage)
        {
            var menu = new GenericMenu();
            Type[] types = ModifiersFor(stage);
            for (int i = 0; i < types.Length; i++)
            {
                Type type = types[i];
                menu.AddItem(new GUIContent(type.Name), false, () => AddModifier(listProperty, type));
            }

            if (types.Length == 0)
                menu.AddDisabledItem(new GUIContent("No modifiers for this stage"));

            menu.DropDown(buttonRect);
        }

        void AddModifier(SerializedProperty listProperty, Type type)
        {
            serializedObject.Update();
            int index = listProperty.arraySize;
            listProperty.arraySize++;
            SerializedProperty element = listProperty.GetArrayElementAtIndex(index);
            element.managedReferenceValue = Activator.CreateInstance(type);
            serializedObject.ApplyModifiedProperties();
        }

        static float Line => EditorGUIUtility.singleLineHeight + 2f;

        static float ElementHeight(SerializedProperty element)
        {
            return Line + (element.managedReferenceValue == null ? 0f : FieldsHeight(element));
        }

        static void DrawElement(Rect rect, SerializedProperty element)
        {
            object value = element.managedReferenceValue;
            if (value == null)
            {
                EditorGUI.LabelField(rect, "(missing modifier)");
                return;
            }

            var label = new Rect(rect.x, rect.y, rect.width, EditorGUIUtility.singleLineHeight);
            EditorGUI.LabelField(label, value.GetType().Name, EditorStyles.boldLabel);
            DrawFields(new Rect(rect.x, rect.y + Line, rect.width, rect.height - Line), element);
        }

        static readonly List<SerializedProperty> FieldBuffer = new List<SerializedProperty>();

        /// <summary>The visible serialized fields of one modifier, in declaration order. The recipe and kit inspectors draw these.</summary>
        internal static void ModifierFields(SerializedProperty element, List<SerializedProperty> fields)
        {
            fields.Clear();
            SerializedProperty end = element.GetEndProperty();
            SerializedProperty child = element.Copy();
            if (!child.NextVisible(true))
                return;

            while (!SerializedProperty.EqualContents(child, end))
            {
                fields.Add(child.Copy());
                if (!child.NextVisible(false))
                    break;
            }
        }

        internal static float FieldsHeight(SerializedProperty element)
        {
            ModifierFields(element, FieldBuffer);
            float height = 0f;
            for (int i = 0; i < FieldBuffer.Count; i++)
                height += FieldHeight(FieldBuffer[i]);
            FieldBuffer.Clear();
            return height;
        }

        internal static void DrawFields(Rect rect, SerializedProperty element)
        {
            ModifierFields(element, FieldBuffer);
            var line = new Rect(rect.x, rect.y, rect.width, EditorGUIUtility.singleLineHeight);
            for (int i = 0; i < FieldBuffer.Count; i++)
            {
                if (DrawField(ref line, FieldBuffer[i]))
                    break;
            }

            FieldBuffer.Clear();
        }

        static float FieldHeight(SerializedProperty field)
        {
            if (IsManagedReference(field, ".IStatusEffect") || IsManagedReference(field, ".IMultiplyPattern"))
                return Line;
            if (IsManagedReference(field, ".IMulticastPattern"))
                return MulticastPatternAngle(field, out _) == null ? Line : Line * 2f;
            return EditorGUI.GetPropertyHeight(field, true) + 2f;
        }

        // True when the field's value was replaced; the rest of the element is drawn on the next event.
        static bool DrawField(ref Rect line, SerializedProperty field)
        {
            if (IsManagedReference(field, ".IStatusEffect"))
                return DrawStatus(ref line, field);
            if (IsManagedReference(field, ".IMultiplyPattern"))
                return DrawPattern(ref line, field);
            if (IsManagedReference(field, ".IMulticastPattern"))
                return DrawMulticastPattern(ref line, field);

            float height = EditorGUI.GetPropertyHeight(field, true);
            EditorGUI.PropertyField(new Rect(line.x, line.y, line.width, height), field, true);
            line.y += height + 2f;
            return false;
        }

        static bool IsManagedReference(SerializedProperty property, string typeSuffix)
        {
            if (property.propertyType != SerializedPropertyType.ManagedReference)
                return false;

            string typeName = property.managedReferenceFieldTypename;
            return typeName != null && typeName.EndsWith(typeSuffix, StringComparison.Ordinal);
        }

        static bool DrawPattern(ref Rect line, SerializedProperty property)
        {
            OptionCache cache = Options;
            object value = property.managedReferenceValue;
            int matched = PatternOptionIndex(cache.Patterns, value);
            string[] labels = PopupLabels(cache.Patterns, cache.PatternLabels, matched, value, out int current);
            int next = EditorGUI.Popup(line, "Pattern", current, labels);
            line.y += Line;
            if (next == current || next < 0 || next >= cache.Patterns.Length)
                return false;

            AssignPatternOption(property, cache.Patterns[next]);
            return true;
        }

        static bool DrawMulticastPattern(ref Rect line, SerializedProperty property)
        {
            OptionCache cache = Options;
            object value = property.managedReferenceValue;
            int matched = value == null ? -1 : MulticastPatternOptionIndex(cache.MulticastPatterns, value);
            string[] labels = PopupLabels(cache.MulticastPatterns, cache.MulticastPatternLabels, matched, value, out int current);
            int next = EditorGUI.Popup(line, "Pattern", current, labels);
            line.y += Line;
            if (next != current && next >= 0 && next < cache.MulticastPatterns.Length)
            {
                AssignMulticastPatternOption(property, cache.MulticastPatterns[next]);
                return true;
            }

            SerializedProperty angle = MulticastPatternAngle(property, out string label);
            if (angle == null)
                return false;
            EditorGUI.PropertyField(line, angle, new GUIContent(label));
            line.y += Line;
            return false;
        }

        static SerializedProperty MulticastPatternAngle(SerializedProperty property, out string label)
        {
            switch (property.managedReferenceValue)
            {
                case RandomConePattern _:
                    label = "Half Angle (°)";
                    return property.FindPropertyRelative("halfAngleDegrees");
                case GridMulticastPattern _:
                    label = "Spread (°)";
                    return property.FindPropertyRelative("spread");
                default:
                    label = null;
                    return null;
            }
        }

        static string[] PopupLabels(PatternOption[] options, string[] labels, int matched, object currentValue, out int current)
        {
            current = matched;
            if (current >= 0)
                return labels;

            var withCurrent = new string[labels.Length + 1];
            Array.Copy(labels, withCurrent, labels.Length);
            string sourceName = currentValue is GridMultiplyPattern grid
                ? grid.SourceName
                : currentValue is GridMulticastPattern multicastGrid
                    ? multicastGrid.SourceName
                    : null;
            if (currentValue == null)
                withCurrent[labels.Length] = "Default (Random Cone 15°)";
            else
                withCurrent[labels.Length] = string.IsNullOrEmpty(sourceName) ? "Grid" : sourceName;
            current = options.Length;
            return withCurrent;
        }

        static bool DrawStatus(ref Rect line, SerializedProperty property)
        {
            OptionCache cache = Options;
            object currentValue = property.managedReferenceValue;
            int current = 0;
            if (currentValue != null)
            {
                int found = Array.IndexOf(cache.Statuses, currentValue.GetType());
                if (found >= 0)
                    current = found + 1;
            }

            int next = EditorGUI.Popup(line, "Status", current, cache.StatusLabels);
            line.y += Line;
            if (next == current)
                return false;

            ModifierKitEditor.AssignStatusEffect(property, next);
            return true;
        }

        sealed class OptionCache
        {
            public PatternOption[] Patterns;
            public string[] PatternLabels;
            public PatternOption[] MulticastPatterns;
            public string[] MulticastPatternLabels;
            public Type[] Statuses;
            public string[] StatusLabels;
        }

        static OptionCache options;

        static OptionCache Options
        {
            get
            {
                if (options != null)
                    return options;

                PatternOption[] patterns = PatternOptions();
                PatternOption[] multicastPatterns = MulticastPatternOptions();
                Type[] statuses = StatusEffects();
                var statusLabels = new string[statuses.Length + 1];
                statusLabels[0] = "None";
                for (int i = 0; i < statuses.Length; i++)
                    statusLabels[i + 1] = ObjectNames.NicifyVariableName(statuses[i].Name);

                options = new OptionCache
                {
                    Patterns = patterns,
                    PatternLabels = Labels(patterns),
                    MulticastPatterns = multicastPatterns,
                    MulticastPatternLabels = Labels(multicastPatterns),
                    Statuses = statuses,
                    StatusLabels = statusLabels
                };
                return options;
            }
        }

        static string[] Labels(PatternOption[] patternOptions)
        {
            var labels = new string[patternOptions.Length];
            for (int i = 0; i < patternOptions.Length; i++)
                labels[i] = patternOptions[i].Label;
            return labels;
        }

        [InitializeOnLoadMethod]
        static void ForgetOptionsOnProjectChange()
        {
            EditorApplication.projectChanged += () => options = null;
        }
    }
}
