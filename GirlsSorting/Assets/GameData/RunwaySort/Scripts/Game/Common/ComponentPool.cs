using System.Collections.Generic;
using UnityEngine;

namespace RunwaySort
{
    /// <summary>Reuses instances of one prefab. Released objects are deactivated and parked under the pool root.</summary>
    public sealed class ComponentPool<T> where T : Component
    {
        readonly T _prefab;
        readonly Transform _root;
        readonly Stack<T> _free = new Stack<T>();

        public ComponentPool(T prefab, Transform root, int prewarm = 0)
        {
            _prefab = prefab;
            _root = root;
            for (int i = 0; i < prewarm; i++)
            {
                T item = Object.Instantiate(_prefab, _root);
                item.gameObject.SetActive(false);
                _free.Push(item);
            }
        }

        public T Get(Transform parent)
        {
            T item = _free.Count > 0 ? _free.Pop() : Object.Instantiate(_prefab, _root);
            Transform t = item.transform;
            if (t.parent != parent) t.SetParent(parent, false);
            item.gameObject.SetActive(true);
            return item;
        }

        public void Release(T item)
        {
            if (item == null) return;
            item.gameObject.SetActive(false);
            item.transform.SetParent(_root, false);
            _free.Push(item);
        }
    }
}
