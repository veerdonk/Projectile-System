using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Serialization;
using UnityEngine;

namespace Veerdonk.ProjectileSystem
{
    /// <summary>
    /// Copies modifiers, statuses, and patterns without listing their fields (ADR-067): a member-wise copy of each object,
    /// then a copy of every field Unity serializes that holds a reference. Fields Unity does not serialize, and
    /// <see cref="UnityEngine.Object"/> references, keep the source's reference.
    /// </summary>
    internal sealed class ModifierCloner
    {
        struct Slot
        {
            public FieldInfo Field;
            public bool ByReference;
        }

        sealed class ReferenceComparer : IEqualityComparer<object>
        {
            public static readonly ReferenceComparer Instance = new ReferenceComparer();

            bool IEqualityComparer<object>.Equals(object x, object y)
            {
                return ReferenceEquals(x, y);
            }

            int IEqualityComparer<object>.GetHashCode(object obj)
            {
                return RuntimeHelpers.GetHashCode(obj);
            }
        }

        static readonly Dictionary<Type, Slot[]> Plans = new Dictionary<Type, Slot[]>();
        static readonly Func<object, object> Memberwise = CreateMemberwise();

        readonly Dictionary<RecipeAsset, Recipe> visited;
        Dictionary<object, object> copies;

        public ModifierCloner(Dictionary<RecipeAsset, Recipe> visited)
        {
            this.visited = visited;
        }

        public IModifier[] CloneList(IModifier[] source)
        {
            if (source == null || source.Length == 0)
                return Array.Empty<IModifier>();

            var clone = new IModifier[source.Length];
            for (int i = 0; i < source.Length; i++)
                clone[i] = (IModifier)CopyObject(source[i]);
            return clone;
        }

        static Func<object, object> CreateMemberwise()
        {
            MethodInfo method = typeof(object).GetMethod(
                "MemberwiseClone",
                BindingFlags.Instance | BindingFlags.NonPublic);
            try
            {
                return (Func<object, object>)Delegate.CreateDelegate(typeof(Func<object, object>), method);
            }
            catch (Exception)
            {
                return source => method.Invoke(source, null);
            }
        }

        object CopyObject(object source)
        {
            if (source == null)
                return null;
            if (source is AnimationCurve curve)
                return new AnimationCurve(curve.keys) { preWrapMode = curve.preWrapMode, postWrapMode = curve.postWrapMode };
            if (source is Gradient gradient)
                return CopyGradient(gradient);

            Type type = source.GetType();
            if (IsShared(type))
                return source;
            if (copies != null && copies.TryGetValue(source, out object done))
                return done;

            object clone = Memberwise(source);
            if (!type.IsValueType)
            {
                if (copies == null)
                    copies = new Dictionary<object, object>(ReferenceComparer.Instance);
                copies.Add(source, clone);
            }

            CopyFields(clone, type);
            Finish(clone);
            return clone;
        }

        static Gradient CopyGradient(Gradient source)
        {
            var copy = new Gradient { mode = source.mode, colorSpace = source.colorSpace };
            copy.SetKeys(source.colorKeys, source.alphaKeys);
            return copy;
        }

        void Finish(object clone)
        {
            switch (clone)
            {
                case Multiply multiply:
                    multiply.BindChild(ResolveChild(multiply.ChildAsset, multiply.ChildRecipe));
                    break;
                case Multicast multicast:
                    multicast.BindExtra(ResolveChild(multicast.ExtraAsset, multicast.ExtraRecipe));
                    break;
            }

            if (clone is IDeserializationCallback callback)
                callback.OnDeserialization(this);
        }

        Recipe ResolveChild(RecipeAsset asset, Recipe runtime)
        {
            if (asset != null)
                return asset.ToRecipe(visited);
            return runtime;
        }

        void CopyFields(object target, Type type)
        {
            Slot[] plan = PlanFor(type);
            for (int i = 0; i < plan.Length; i++)
            {
                FieldInfo field = plan[i].Field;
                object value = field.GetValue(target);
                if (value == null)
                    continue;

                field.SetValue(target, plan[i].ByReference ? CopyReference(value) : CopyInline(value));
            }
        }

        object CopyReference(object value)
        {
            if (value is Array array && array.Rank == 1)
            {
                var copy = (Array)array.Clone();
                for (int i = 0; i < copy.Length; i++)
                    copy.SetValue(CopyObject(copy.GetValue(i)), i);
                return copy;
            }

            if (IsList(value.GetType()))
            {
                var source = (IList)value;
                var copy = (IList)Activator.CreateInstance(value.GetType());
                for (int i = 0; i < source.Count; i++)
                    copy.Add(CopyObject(source[i]));
                return copy;
            }

            return CopyObject(value);
        }

        object CopyInline(object value)
        {
            Type type = value.GetType();
            if (value is Array array)
            {
                var copy = (Array)array.Clone();
                if (NeedsCopy(type.GetElementType()))
                {
                    for (int i = 0; i < copy.Length; i++)
                    {
                        object element = copy.GetValue(i);
                        if (element != null)
                            copy.SetValue(CopyInline(element), i);
                    }
                }

                return copy;
            }

            if (IsList(type))
            {
                var source = (IList)value;
                var copy = (IList)Activator.CreateInstance(type);
                bool deep = NeedsCopy(type.GetGenericArguments()[0]);
                for (int i = 0; i < source.Count; i++)
                {
                    object element = source[i];
                    copy.Add(deep && element != null ? CopyInline(element) : element);
                }

                return copy;
            }

            if (type.IsValueType)
            {
                CopyFields(value, type);
                return value;
            }

            return CopyObject(value);
        }

        static Slot[] PlanFor(Type type)
        {
            lock (Plans)
            {
                if (Plans.TryGetValue(type, out Slot[] cached))
                    return cached;
            }

            var slots = new List<Slot>();
            for (Type current = type; current != null && current != typeof(object); current = current.BaseType)
            {
                FieldInfo[] fields = current.GetFields(
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                for (int i = 0; i < fields.Length; i++)
                {
                    FieldInfo field = fields[i];
                    if (field.IsInitOnly || field.IsNotSerialized)
                        continue;

                    if (field.IsDefined(typeof(SerializeReference), false))
                    {
                        slots.Add(new Slot { Field = field, ByReference = true });
                        continue;
                    }

                    if (!field.IsPublic && !field.IsDefined(typeof(SerializeField), false))
                        continue;
                    if (NeedsCopy(field.FieldType))
                        slots.Add(new Slot { Field = field });
                }
            }

            Slot[] plan = slots.ToArray();
            lock (Plans)
                Plans[type] = plan;
            return plan;
        }

        static bool NeedsCopy(Type type)
        {
            if (type.IsArray)
                return type.GetArrayRank() == 1 && IsInline(type.GetElementType());
            if (IsList(type))
                return IsInline(type.GetGenericArguments()[0]);
            if (IsLeaf(type) || !IsInline(type))
                return false;
            if (type.IsValueType)
                return !IsShared(type) && PlanFor(type).Length > 0;
            return true;
        }

        static bool IsInline(Type type)
        {
            if (IsLeaf(type) || type == typeof(AnimationCurve) || type == typeof(Gradient))
                return true;
            if (IsSystem(type) || type.IsArray || IsList(type))
                return false;
            if (type.IsValueType)
                return IsShared(type) || type.IsSerializable;
            return type.IsClass && !type.IsAbstract && type.IsSerializable && !IsShared(type);
        }

        static bool IsLeaf(Type type)
        {
            return type.IsPrimitive
                || type.IsEnum
                || type.IsPointer
                || type == typeof(string)
                || typeof(UnityEngine.Object).IsAssignableFrom(type);
        }

        static bool IsShared(Type type)
        {
            if (IsLeaf(type) || IsSystem(type) || typeof(Delegate).IsAssignableFrom(type))
                return true;

            string space = type.Namespace;
            return space != null
                && (space == "UnityEngine"
                    || space.StartsWith("UnityEngine.", StringComparison.Ordinal)
                    || space.StartsWith("Unity.", StringComparison.Ordinal));
        }

        static bool IsSystem(Type type)
        {
            string space = type.Namespace;
            return space != null && (space == "System" || space.StartsWith("System.", StringComparison.Ordinal));
        }

        static bool IsList(Type type)
        {
            return type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>);
        }
    }
}
