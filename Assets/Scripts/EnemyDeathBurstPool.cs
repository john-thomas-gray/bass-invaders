using System.Collections.Generic;
using UnityEngine;

namespace CandyCruisers
{
    // Scene-owned storage, deliberately outside the moving enemy hierarchy.
    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class EnemyDeathBurstPool : MonoBehaviour
    {
        private readonly Stack<EnemyDeathBurst> normal = new Stack<EnemyDeathBurst>();
        private readonly Stack<EnemyDeathBurst> colorClear = new Stack<EnemyDeathBurst>();
        private Transform storage;
        private bool disposing;
        public int AllocationCount { get; private set; }
        public int AvailableCount => normal.Count + colorClear.Count;

        public void Prepare(int capacity)
        {
            EnsureStorage();
            for (int i = normal.Count; i < capacity; i++) Return(Allocate(false));
            for (int i = colorClear.Count; i < capacity; i++) Return(Allocate(true));
            // Warm the lazily generated fallback sprites before the first kill.
            _ = EnemyPlaceholderArt.SpaceDust;
            _ = EnemyPlaceholderArt.Triangle;
        }

        private void EnsureStorage()
        {
            if (storage != null) return;
            storage = new GameObject("Enemy death effect pool").transform;
            // Follow the owning scene even when fixtures live in an additive scene.
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(storage.gameObject, gameObject.scene);
            storage.gameObject.SetActive(false);
        }

        private EnemyDeathBurst Allocate(bool clear)
        {
            AllocationCount++;
            return EnemyDeathBurst.Allocate(clear);
        }

        internal EnemyDeathBurst Rent(bool clear)
        {
            EnsureStorage();
            var available = clear ? colorClear : normal;
            while (available.Count > 0)
            {
                var effect = available.Pop();
                if (effect != null) return effect;
            }
            // More than a full formation can overlap; grow rather than drop particles.
            return Allocate(clear);
        }

        internal void Return(EnemyDeathBurst effect)
        {
            if (disposing || effect == null) return;
            effect.gameObject.SetActive(false);
            // Scene unload may destroy storage before a cue releases its lease. Returning
            // must never create a new root in that unloading scene; only Prepare/Rent do so.
            if (storage == null)
            {
                if (Application.isPlaying) Destroy(effect.gameObject);
                else DestroyImmediate(effect.gameObject);
                return;
            }
            effect.transform.SetParent(storage, false);
            (effect.ColorClear ? colorClear : normal).Push(effect);
        }

        private void OnDestroy()
        {
            disposing = true;
            if (storage == null) return;
            if (Application.isPlaying) Destroy(storage.gameObject);
            else DestroyImmediate(storage.gameObject);
        }
    }
}
