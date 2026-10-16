#if UNITY_EDITOR
using JuegoTI.Combat;
using UnityEngine;

// Disposable Play Mode counter, excluded from player builds. Not an enemy or a saved prefab.
[AddComponentMenu("")]
public sealed class Phase3ValidationTarget : MonoBehaviour, IDamageable
{
    public int Hits { get; private set; }
    public float TotalDamage { get; private set; }
    public float LastDamage { get; private set; }
    public void TakeDamage(float damage) { Hits++; LastDamage = damage; TotalDamage += damage; }
}
#endif
