using System;
using System.Collections;
using UnityEngine;

public class Health : MonoBehaviour
{
    public float maxHealth = 100f;
    public float deathDuration = 1f;

    public float CurrentHealth { get; private set; }
    public bool IsDead { get; private set; }

    public event Action<float, float> OnHealthChanged;
    public event Action OnDied;

    void Awake() => CurrentHealth = maxHealth;

    void Start()
    {
        if (HUDManager.Instance != null) HUDManager.Instance.RegisterPlayer(this);
    }

    void OnDestroy()
    {
        if (HUDManager.Instance != null) HUDManager.Instance.UnregisterPlayer(this);
    }

    public void TakeDamage(float amount)
    {
        if (TryGetComponent(out NetworkPlayer networkPlayer))
        {
            networkPlayer.Damage(amount);
            return;
        }
        if (IsDead) return;
        CurrentHealth = Mathf.Max(0f, CurrentHealth - amount);
        OnHealthChanged?.Invoke(CurrentHealth, maxHealth);
        if (CurrentHealth <= 0f) StartCoroutine(Die());
    }

    public void SetNetworkHealth(float value)
    {
        float previous = CurrentHealth;
        CurrentHealth = Mathf.Clamp(value, 0f, maxHealth);
        if (previous > 0f && CurrentHealth <= 0f && !IsDead)
        {
            IsDead = true;
            OnDied?.Invoke();
            if (TryGetComponent(out Animator deathAnimator)) deathAnimator.SetTrigger("morir");
        }
        else if (IsDead && CurrentHealth > 0f)
        {
            IsDead = false;
            if (TryGetComponent(out Animator respawnAnimator))
            {
                respawnAnimator.Rebind();
                respawnAnimator.Update(0f);
            }
        }
        OnHealthChanged?.Invoke(CurrentHealth, maxHealth);
    }

    IEnumerator Die()
    {
        IsDead = true;
        OnDied?.Invoke();
        if (TryGetComponent(out PlayerControl control)) control.enabled = false;
        if (TryGetComponent(out Rigidbody2D rb))
        {
            rb.linearVelocity = Vector2.zero;
            rb.simulated = false;
        }
        if (TryGetComponent(out Animator animator)) animator.SetTrigger("morir");
        yield return new WaitForSeconds(deathDuration);
        gameObject.SetActive(false);
    }
}
