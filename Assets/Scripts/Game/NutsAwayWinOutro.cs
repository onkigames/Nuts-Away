using System;
using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;

/// <summary>
/// On a win, one after the other:
/// 1) the last box starts closing,
/// 2) the extra slots shrink away in a wave (left to right),
/// 3) once the last box has flown away, the top bar (restart, level, pause) slides up off the screen,
/// 4) then the Win panel / level swipe starts (onDone).
/// </summary>
public class NutsAwayWinOutro : MonoBehaviour
{
    private const float SlotStart = 0.1f;     // after the win: let the last box's lid start falling first
    private const float SlotTime = 0.25f;
    private const float SlotStagger = 0.08f;
    private const float BarGap = 0.05f;       // after the box has flown away
    private const float BarTime = 0.3f;
    private const float MaxBoxWait = 2f;
    public const float TopBarLift = 450f;     // canvas units, same as the level swipe

    /// <summary>The top bar has already gone up for this win (the level swipe then leaves it alone).</summary>
    public static bool TopBarUp { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Reset()
    {
        TopBarUp = false;
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += (s, m) => TopBarUp = false;
    }

    /// <summary>Plays the outro; onDone runs when the top bar is up. hideSlots false keeps the extra slots
    /// (level swipe: the slots are the same in the next level).</summary>
    public static void Play(bool hideSlots, Action onDone)
    {
        var runner = new GameObject("[Win Outro]").AddComponent<NutsAwayWinOutro>();
        runner.StartCoroutine(runner.Run(hideSlots, onDone));
    }

    private IEnumerator Run(bool hideSlots, Action onDone)
    {
        // 2) extra slots: wave out, left to right
        var game = NutsAwayGame.Instance;
        float slotsEnd = 0f;
        if (game != null && hideSlots)
        {
            slotsEnd = SlotStart;
            var slots = new List<Transform>();
            foreach (var s in game.ExtraSlots)
                if (s != null && s.gameObject.activeInHierarchy) slots.Add(s.transform);
            var cam = Camera.main;
            if (cam != null) slots.Sort((a, b) => cam.WorldToScreenPoint(a.position).x.CompareTo(cam.WorldToScreenPoint(b.position).x));
            for (int i = 0; i < slots.Count; i++)
            {
                var t = slots[i];
                t.DOKill();
                t.DOScale(Vector3.zero, SlotTime).SetDelay(SlotStart + i * SlotStagger).SetEase(Ease.InBack)
                    .SetUpdate(true).SetLink(t.gameObject);
            }
            if (slots.Count > 0) slotsEnd = SlotStart + (slots.Count - 1) * SlotStagger + SlotTime;
        }

        // 3) wait for the wave and for the last box to fly away, then the top bar goes up
        float start = Time.unscaledTime;
        while (Time.unscaledTime - start < slotsEnd) yield return null;
        while (game != null && game.AnyBoxOnScreen && Time.unscaledTime - start < MaxBoxWait) yield return null;
        float gapEnd = Time.unscaledTime + BarGap;
        while (Time.unscaledTime < gapEnd) yield return null;

        var ui = FindFirstObjectByType<NutsAwayUI>();
        if (ui != null && !TopBarUp)
        {
            TopBarUp = true;
            foreach (var rt in ui.TopBarItems)
                if (rt != null)
                    rt.DOAnchorPosY(rt.anchoredPosition.y + TopBarLift, BarTime).SetEase(Ease.InSine)
                        .SetUpdate(true).SetLink(rt.gameObject);
        }

        // 4) Win panel / level swipe, together with the top bar going up
        onDone?.Invoke();
        float barEnd = Time.unscaledTime + BarTime;
        while (Time.unscaledTime < barEnd) yield return null;
        Destroy(gameObject);
    }
}
