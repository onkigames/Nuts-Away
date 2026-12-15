using DG.Tweening;
using UnityEngine;

/// <summary>Idle loops from Bouncy Breaker (item intro): pulse, glow breathe + spin, sparkle twinkle.</summary>
public class UIIdleLoops : MonoBehaviour
{
	[SerializeField] private RectTransform[] Pulse;
	[SerializeField] private float PulseScale = 1.04f;
	[SerializeField] private float PulseDuration = 0.9f;
	[SerializeField] private RectTransform[] Glow;
	[SerializeField] private float GlowScale = 1.08f;
	[SerializeField] private float GlowDuration = 1.2f;
	[SerializeField] private float GlowSpinSeconds;
	[SerializeField] private RectTransform[] Sparkles;
	[SerializeField] private Vector2 SparkleDuration = new Vector2(0.5f, 0.9f);

	private Sequence _idle;

	private void OnEnable() => Play();

	private void OnDisable() => Stop();

	public void Play()
	{
		Stop();
		_idle = DOTween.Sequence().SetUpdate(true);

		foreach (RectTransform item in Pulse)
		{
			if (item == null) continue;
			item.localScale = Vector3.one;
			_idle.Insert(0f, item.DOScale(PulseScale, PulseDuration).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo));
		}

		foreach (RectTransform item in Glow)
		{
			if (item == null) continue;
			item.localScale = Vector3.one;
			_idle.Insert(0f, item.DOScale(GlowScale, GlowDuration).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo));
			if (GlowSpinSeconds > 0f)
				_idle.Insert(0f, item.DORotate(new Vector3(0f, 0f, -360f), GlowSpinSeconds, RotateMode.FastBeyond360)
					.SetEase(Ease.Linear).SetLoops(-1));
		}

		foreach (RectTransform item in Sparkles)
		{
			if (item == null) continue;
			item.localScale = Vector3.one * 0.2f;
			float delay = Random.Range(0f, 1.2f);
			float duration = Random.Range(SparkleDuration.x, SparkleDuration.y);
			_idle.Insert(delay, item.DOScale(1f, duration).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo));
		}
	}

	public void Stop()
	{
		_idle?.Kill();
		_idle = null;
	}
}
