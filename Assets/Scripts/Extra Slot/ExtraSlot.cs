using UnityEngine;

public class ExtraSlot : MonoBehaviour
{
    [SerializeField] private Transform particlePoint;
    public Transform ParticlePoint => particlePoint;
    [SerializeField] private ParticleSystem standHitParticle;
    public void PlayStandHit()=> standHitParticle.Play();
}
