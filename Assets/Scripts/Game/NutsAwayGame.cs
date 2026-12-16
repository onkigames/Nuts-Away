using System;
using System.Collections.Generic;
using System.Linq;
using DG.Tweening;
using NaughtyAttributes;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Nuts Away rules:
/// - Tap the nut nearest an open end (path not locked) to rescue it.
/// - It goes to an active box of its color (2 active boxes, 3 nuts each), otherwise to one of 5 temporary slots.
/// - A box with 3 nuts completes and the next box from the queue takes its place.
/// - Every rescue counts all locks down by one. Hidden nuts reveal when they become removable.
/// - Win: all pipes empty. Lose: all temporary slots full (or no move left).
/// Logic is instant; animations follow it.
/// </summary>
[DefaultExecutionOrder(100)] // after the pipes have spawned their nuts
public class NutsAwayGame : MonoBehaviour
{
    public enum State { Playing, Won, Lost }

    public static NutsAwayGame Instance { get; private set; }

    [Header("Pipes (empty = all RodGenerators in the scene)")]
    [SerializeField] private List<RodGenerator> rods = new List<RodGenerator>();

    [Header("Boxes")]
    [SerializeField] private NutBox boxPrefab;
    [Tooltip("The 2 places where active boxes sit")]
    [SerializeField] private Transform[] activeBoxPoints = new Transform[2];
    [Tooltip("Entry height/depth for new boxes. Each box enters in its own column; horizontal offset is ignored.")]
    [SerializeField] private Transform boxEnterPoint;

    [Tooltip("Where completed boxes leave to (optional)")] [SerializeField]
    private Transform boxExitPoint;
    [Tooltip("Build the box order from the level automatically")]
    [SerializeField] private bool autoBoxQueue = true;
    [SerializeField] private List<ColorType> boxQueue = new List<ColorType>();
    [Tooltip("A new box takes the earliest queued color that differs from the other active box (waits if none)")]
    [SerializeField] private bool skipSameColorAsOtherBox = true;

    [Header("Extra Slots")]
    [Tooltip("5 slot transforms. Leave empty and set Slot Row to auto-create them.")]
    [UnityEngine.Serialization.FormerlySerializedAs("tempSlots")]
    [SerializeField] private ExtraSlot[] extraSlots = new ExtraSlot[0];
    [SerializeField] private Transform slotRow;
    [SerializeField] private int slotCount = 5;
    [SerializeField] private float slotSpacing = 1.1f;
    [Tooltip("Delay between nuts leaving the slots for a box (wave), seconds")]
    [SerializeField] private float slotTransferStagger = 0.09f;
    private int _transferWave;
    [Tooltip("Nut size on a slot post: 1 = fits the post like it fits the pipes")]
    [SerializeField] private float nutFitOnPost = 1f;
    [Tooltip("Where the nut rests on the slot post: 0 = at the base, 1 = at the tip")]
    [Range(0f, 1f)] [SerializeField] private float nutRestOnPost = 0.45f;
    public float NutSizeInSlot => nutFitOnPost;
    public System.Collections.Generic.IReadOnlyList<ExtraSlot> ExtraSlots => extraSlots;

    [Header("Rules (open design decisions)")]
    [Tooltip("Matching nuts in temporary slots jump into a newly active box")]
    [SerializeField] private bool autoTransferFromSlots = true;
    [Tooltip("Lose when no nut can be rescued anymore (e.g. everything left is behind locks)")]
    [SerializeField] private bool loseWhenNoMoves = true;
    [Tooltip("Check 'slots full' before 'all pipes empty' (level prototype rule)")]
    [SerializeField] private bool loseCheckedFirst = true;

    [Header("Revive (Play On)")]
    [Tooltip("Play On adds one temporary slot; how many times per level (1 = one extra slot only)")]
    [SerializeField] private int maxExtraSlots = 1;
    [Tooltip("Model of the slot Play On adds (placed with the prefab's own local position / rotation / scale). Empty = copy the last slot's marker")]
    [SerializeField] private ExtraSlot extraSlotPrefab;

    [Header("Events")]
    public ActionContainer onWin;
    public ActionContainer onLose;
    public event Action<State> StateChanged;

    public State CurrentState { get; private set; } = State.Playing;
    public string LoseReason { get; private set; }
    public IReadOnlyList<ColorType> UpcomingBoxes => _pending;
    public event Action BoxesChanged;

    private NutBox[] _active = new NutBox[0];

    /// <summary>A box is still on screen (e.g. the last one closing / flying away after the win).</summary>
    public bool AnyBoxOnScreen
    {
        get
        {
            foreach (var b in _active) if (b != null) return true;
            return false;
        }
    }
    private Bead[] _slotNuts = new Bead[0];
    private readonly List<ColorType> _pending = new List<ColorType>();
    private readonly HashSet<Bead> _landedSlotNuts = new HashSet<Bead>();
    private bool _begun;
    private int _revives;
    public const string SlotsFullReason = "Temporary slots full";
    /// <summary>Lost because the temporary slots are full and a continue is still available.</summary>
    public bool CanRevive => CurrentState == State.Lost && LoseReason == SlotsFullReason && _revives < maxExtraSlots && extraSlots.Length > 0;
    private bool _slotsReady;

    private void Awake()
    {
        Instance = this;
        Application.targetFrameRate = 60;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }
    [ShowNativeProperty]
    public int MissionProgress => AnalyticsEventsManager.MissionProgress();
   
    private void Start()
    {
        if (_begun) return;   // a level loader already started a level
        if (NutsAwayLevelLoader.Instance != null && NutsAwayLevelLoader.Instance.LoadsOnStart) return;
        var found = rods != null && rods.Count > 0 ? rods : FindObjectsByType<RodGenerator>(FindObjectsSortMode.None).ToList();
        BeginLevel(found, autoBoxQueue ? null : boxQueue);
    }

    /// <summary>
    /// Starts a level with these (already spawned) pipes.
    /// queue = box colors in order; null builds it from the nuts.
    /// </summary>
    public void BeginLevel(List<RodGenerator> levelRods, List<ColorType> queue)
    {
        ClearLevel();
        _begun = true;
        rods = levelRods ?? new List<RodGenerator>();
        foreach (var r in rods) if (!r.IsSpawned) r.Spawn();

        SetupSlots();
        boxQueue = queue != null ? new List<ColorType>(queue) : BuildBoxQueue();
        ValidateLevel();

        CurrentState = State.Playing;
        LoseReason = null;
        _pending.Clear();
        _pending.AddRange(boxQueue);
        _active = new NutBox[activeBoxPoints.Length];
        FillEmptyBoxes(0f, 0.1f);
        StateChanged?.Invoke(CurrentState);
    }

    /// <summary>Removes boxes and stored nuts of the current level.</summary>
    public void ClearLevel()
    {
        _landedSlotNuts.Clear();
        if (_active != null)
            foreach (var b in _active)
                if (b != null) Destroy(b.gameObject);
        _active = new NutBox[activeBoxPoints.Length];
        if (_slotNuts != null)
            for (int i = 0; i < _slotNuts.Length; i++)
            {
                if (_slotNuts[i] != null) Destroy(_slotNuts[i].gameObject);
                _slotNuts[i] = null;
            }
        if (_begun)
        {
            // nuts still flying, completed boxes still leaving
            foreach (var bead in FindObjectsByType<Bead>(FindObjectsSortMode.None))
                if (bead.ParentRod == null) Destroy(bead.gameObject);
            foreach (var box in FindObjectsByType<NutBox>(FindObjectsSortMode.None))
                Destroy(box.gameObject);
        }
        _pending.Clear();
        CurrentState = State.Playing;
    }

    // ------------------------------------------------------------ setup

    /// <summary>Changing Slot Spacing in the inspector re-lays the slot row right away (edit and play mode).</summary>
    private void OnValidate()
    {
        if (_revives == 0) LayoutSlots();
    }

    /// <summary>Slots centred on the row, slotSpacing apart (keeps each slot's y / z).</summary>
    private void LayoutSlots()
    {
        if (extraSlots == null) return;
        int n = extraSlots.Length;
        for (int i = 0; i < n; i++)
        {
            var t = extraSlots[i] != null ? extraSlots[i].transform : null;
            if (t == null) continue;
            var p = t.localPosition;
            float x = (i - (n - 1) * 0.5f) * slotSpacing;
            if (!Mathf.Approximately(p.x, x)) t.localPosition = new Vector3(x, p.y, p.z);
        }
    }

    private void SetupSlots()
    {
        if (_slotsReady) return;
        _slotsReady = true;
        if ((extraSlots == null || extraSlots.Length == 0) && slotRow != null)
        {
            extraSlots = new ExtraSlot[slotCount];
            for (int i = 0; i < slotCount; i++)
            {
                var extraSlot = extraSlotPrefab != null
                    ? Instantiate(extraSlotPrefab)
                    : new GameObject("Slot " + i).AddComponent<ExtraSlot>();
                var t = extraSlot.transform;
                t.name = "Slot " + i;
                t.SetParent(slotRow, false);
                t.localPosition = new Vector3((i - (slotCount - 1) * 0.5f) * slotSpacing, 0f, 0f);
                extraSlots[i] = extraSlot;
            }
        }
        LayoutSlots();
        _slotNuts = new Bead[extraSlots.Length];
        if (extraSlots.Length == 0) Debug.LogWarning("[NutsAway] No temporary slots set up", this);
    }

    /// <summary>
    /// One box per 3 nuts of a color. Boxes whose nuts are reachable earlier (fewer nuts in front of them) come first.
    /// </summary>
    private List<ColorType> BuildBoxQueue()
    {
        var depthByColor = new Dictionary<ColorType, List<int>>();
        foreach (var rod in rods)
        {
            var list = rod.Beads;
            for (int i = 0; i < list.Count; i++)
            {
                var b = list[i];
                int depth = Mathf.Min(rod.Beads.Count(o => o.Distance > b.Distance), rod.Beads.Count(o => o.Distance < b.Distance));
                if (!depthByColor.TryGetValue(b.colorType, out var d)) depthByColor[b.colorType] = d = new List<int>();
                d.Add(depth);
            }
        }

        var groups = new List<(ColorType color, int key)>();
        foreach (var kv in depthByColor)
        {
            var depths = kv.Value.OrderBy(x => x).ToList();
            for (int i = 0; i < depths.Count; i += NutBox.Capacity)
                groups.Add((kv.Key, depths[Mathf.Min(i + NutBox.Capacity - 1, depths.Count - 1)]));
        }
        return groups.OrderBy(g => g.key).Select(g => g.color).ToList();
    }

    private void ValidateLevel()
    {
        var counts = new Dictionary<ColorType, int>();
        foreach (var rod in rods)
            foreach (var b in rod.Beads)
                counts[b.colorType] = (counts.TryGetValue(b.colorType, out var c) ? c : 0) + 1;
        foreach (var kv in counts)
        {
            if (kv.Value % NutBox.Capacity != 0)
                Debug.LogWarning("[NutsAway] " + kv.Value + " " + kv.Key + " nuts: not a multiple of 3, a box can never complete", this);
            int boxes = boxQueue.Count(c => c == kv.Key);
            if (boxes * NutBox.Capacity < kv.Value)
                Debug.LogWarning("[NutsAway] Box queue has " + boxes + " " + kv.Key + " boxes for " + kv.Value + " nuts", this);
        }
    }

    // ------------------------------------------------------------ rescue

    public void TryRescue(RodGenerator rod, Bead bead)
    {
        if (CurrentState != State.Playing || bead.IsExiting) return;
        if (!rod.TryGetExitDir(bead, out int dir)) { rod.BumpBlocked(bead); return; }

        // destination: matching active box, else a free temporary slot
        NutBox box = FindBoxFor(bead.colorType);
        Transform target;
        int slot = -1;
        if (box != null) target = box.Reserve();
        else
        {
            slot = Array.IndexOf(_slotNuts, null);
            if (slot < 0) return;   // can't happen while playing (full slots = lose)
            _slotNuts[slot] = bead;
            target = SlotTarget(slot);
        }

        rod.Detach(bead);
        foreach (var r in rods) r.TickLocks();
        int reservedSlot = slot;
        NutsAwaySfx.Play(NutsAwaySfx.Sfx.NutOut);
        bead.Rescue(dir, target, box != null ? (Action)box.OnNutLanded : () =>
        {
            if (reservedSlot >= _slotNuts.Length || _slotNuts[reservedSlot] != bead) return;
            _landedSlotNuts.Add(bead);
            TransferToReadyBoxes();
            CheckEnd();
        }, 0f, box != null);
        foreach (var r in rods) r.RefreshReveals();

        if (box != null && box.IsFull) CompleteBox(box);
        CheckEnd();
    }

    /// <summary>True when a ready, not full box of this colour is waiting (tutorial hint).</summary>
    public bool HasBoxFor(ColorType color) => FindBoxFor(color) != null;

    private NutBox FindBoxFor(ColorType color)
    {
        foreach (var b in _active)
            if (b != null && b.IsReady && b.Color == color && !b.IsFull) return b;
        return null;
    }

    private void CompleteBox(NutBox box)
    {
        int i = Array.IndexOf(_active, box);
        if (i < 0) return;
        Vector3 exit = boxExitPoint != null ? boxExitPoint.position : box.transform.position + Vector3.up * 3f;
        // Keep the place occupied until all nuts land and the completed box finishes leaving.
        box.MarkCompleted(exit, () =>
        {
            if (i >= _active.Length || _active[i] != box) return;
            _active[i] = null;
            FillEmptyBoxes(0f, 0f);
            BoxesChanged?.Invoke();
            CheckEnd();
        });
    }

    /// <summary>Every empty box place takes the next allowed color; a box that waited can come in now.</summary>
    private void FillEmptyBoxes(float delay, float stagger)
    {
        bool changed = false;
        for (int i = 0; i < _active.Length; i++)
        {
            if (_active[i] != null) continue;
            _active[i] = SpawnNextBox(i, delay + i * stagger);
            if (_active[i] == null) continue;
            changed = true;
        }
        if (changed) BoxesChanged?.Invoke();
    }

    private NutBox SpawnNextBox(int index, float delay)
    {
        if (boxPrefab == null || activeBoxPoints[index] == null) return null;
        int k = NextQueueIndex(index);
        if (k < 0) return null;
        var color = _pending[k];
        _pending.RemoveAt(k);

        var point = activeBoxPoints[index];
        var box = Instantiate(boxPrefab, point.position, point.rotation);
        box.Setup(color);
        Vector3 entryOffset = boxEnterPoint != null ? point.InverseTransformPoint(boxEnterPoint.position) : Vector3.up * 3f;
        entryOffset.x = 0f;
        if (entryOffset.sqrMagnitude < 9f) entryOffset = Vector3.up * 3f;
        Vector3 from = point.TransformPoint(entryOffset);
        box.PlayEnter(from, point.position, delay, () =>
        {
            if (index >= _active.Length || _active[index] != box) return;
            TransferToReadyBoxes();
            CheckEnd();
        });
        return box;
    }

    private int NextQueueIndex(int index)
    {
        if (_pending.Count == 0) return -1;
        if (!skipSameColorAsOtherBox) return 0;
        for (int k = 0; k < _pending.Count; k++)
        {
            bool clash = false;
            for (int j = 0; j < _active.Length; j++)
                if (j != index && _active[j] != null && _active[j].Color == _pending[k]) clash = true;
            if (!clash) return k;
        }
        return -1;   // wait until the other box completes
    }

    /// <summary>Matching nuts waiting in temporary slots jump into the new box.</summary>
    private void TransferFromSlots(NutBox box)
    {
        if (box == null || !box.IsReady || box.IsFull) return;
        for (int s = 0; s < _slotNuts.Length && !box.IsFull; s++)
        {
            var nut = _slotNuts[s];
            if (nut == null || nut.colorType != box.Color || !_landedSlotNuts.Contains(nut)) continue;
            _slotNuts[s] = null;
            _landedSlotNuts.Remove(nut);
            var target = box.Reserve();
            float delay = _transferWave++ * Mathf.Max(0f, slotTransferStagger);   // wave: one after another
            if (delay <= 0f) nut.FlyTo(target, box.OnNutLanded, 0f, true);
            else DOVirtual.DelayedCall(delay, () => { if (nut != null) nut.FlyTo(target, box.OnNutLanded, 0f, true); })
                .SetLink(nut.gameObject);
        }
        if (box.IsFull) CompleteBox(box);
    }

    private void TransferToReadyBoxes()
    {
        if (!autoTransferFromSlots) return;
        _transferWave = 0;
        foreach (var box in _active) TransferFromSlots(box);
    }

    // ------------------------------------------------------------ end of level

    /// <summary>A box got full or started its exit flight: the level may be won now.</summary>
    public void OnBoxProgress() => CheckEnd();

    private void CheckEnd()
    {
        if (CurrentState != State.Playing) return;

        // Win as soon as the last box is full (its last nut has landed): closing and flying away play over the win.
        if (rods.All(r => r.IsEmpty) && !_slotNuts.Any(n => n != null) &&
            _active.All(b => b == null || b.IsLeaving || b.Landed >= NutBox.Capacity || (b.IsReady && !b.IsFull)))
        {
            SetState(State.Won, null);
            return;
        }

        bool slotsFull = _slotNuts.Length > 0 && _slotNuts.All(n => n != null);
        // Incoming boxes and nuts can free slots once their animations finish.
        bool waitingForAnimations = _active.Any(b => b != null && (!b.IsReady || b.IsFull))
            || _slotNuts.Any(n => n != null && !_landedSlotNuts.Contains(n));
        if (waitingForAnimations) return;
        if (loseCheckedFirst && slotsFull) { SetState(State.Lost, SlotsFullReason); return; }
        if (rods.All(r => r.IsEmpty)) { SetState(State.Won, null); return; }
        if (slotsFull) { SetState(State.Lost, SlotsFullReason); return; }
        if (loseWhenNoMoves && !rods.Any(r => r.HasRemovableNut())) SetState(State.Lost, "No moves left");
    }

    private void SetState(State state, string reason)
    {
        CurrentState = state;
        LoseReason = reason;
        Debug.Log("[NutsAway] " + state + (reason != null ? " (" + reason + ")" : ""), this);
        StateChanged?.Invoke(state);   // analytics read the level that was played
        if (state == State.Won)
        {
            if (NutsAwayLevelLoader.Instance != null) NutsAwayLevelLoader.Instance.CompleteLevel();
            NutsAwayHaptics.Play(NutsAwayHaptics.Type.Win);
            onWin.FireAction();
        }
        else if (state == State.Lost)
        {
            NutsAwayHaptics.Play(NutsAwayHaptics.Type.Lose);
            onLose.FireAction();
        }
    }

    // ------------------------------------------------------------ revive

    /// <summary>Play On: one more temporary slot, then the level goes on.</summary>
    public void Revive()
    {
        if (!CanRevive) return;
        _revives++;
        AddSlot();
        CurrentState = State.Playing;
        LoseReason = null;
        StateChanged?.Invoke(CurrentState);
        TransferToReadyBoxes();
    }

    /// <summary>Where a nut goes in slot i: the point on the slot's post (or the slot itself without a post).</summary>
    private Transform SlotTarget(int i)
    {
        var slot = extraSlots[i] != null ? extraSlots[i].transform : null;
        var point = EnsureNutPoint(slot);
        return point != null ? point.transform : slot;
    }

    /// <summary>
    /// Finds the post of the slot model (its longest, thinnest mesh) and puts a NutSlotPoint on it:
    /// forward = post axis (base -> tip), positioned nutRestOnPost along it.
    /// </summary>
    private NutSlotPoint EnsureNutPoint(Transform slot)
    {
        if (slot == null) return null;
        foreach (Transform child in slot)
            if (child.TryGetComponent(out NutSlotPoint existing)) return existing;

        MeshFilter post = null;
        float best = 1.3f;   // must be clearly longer than wide
        foreach (var mf in slot.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null || mf.GetComponentInParent<Bead>() != null) continue;
            Vector3 s = mf.sharedMesh.bounds.size;
            int a = MaxAxis(s);
            float ratio = s[a] / Mathf.Max(1e-4f, Mathf.Max(s[(a + 1) % 3], s[(a + 2) % 3]));
            if (ratio > best) { best = ratio; post = mf; }
        }
        if (post == null) return null;

        Bounds b = post.sharedMesh.bounds;
        int axis = MaxAxis(b.size);
        Vector3 dirLocal = Vector3.zero;
        dirLocal[axis] = 1f;
        Vector3 endA = post.transform.TransformPoint(b.center + dirLocal * b.extents[axis]);
        Vector3 endB = post.transform.TransformPoint(b.center - dirLocal * b.extents[axis]);

        // tip = the end away from the rest of the model (the base disc); without a base, the end nearer the camera
        Vector3 baseCenter = Vector3.zero;
        int others = 0;
        foreach (var r in slot.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (r.gameObject == post.gameObject || r.GetComponentInParent<Bead>() != null) continue;
            baseCenter += r.bounds.center;
            others++;
        }
        Vector3 tip, root;
        if (others > 0)
        {
            baseCenter /= others;
            bool aIsTip = (endA - baseCenter).sqrMagnitude >= (endB - baseCenter).sqrMagnitude;
            tip = aIsTip ? endA : endB;
            root = aIsTip ? endB : endA;
        }
        else
        {
            var cam = Camera.main;
            Vector3 camPos = cam != null ? cam.transform.position : Vector3.back * 100f;
            bool aIsTip = (endA - camPos).sqrMagnitude <= (endB - camPos).sqrMagnitude;
            tip = aIsTip ? endA : endB;
            root = aIsTip ? endB : endA;
        }

        Vector3 axisWorld = tip - root;
        float length = axisWorld.magnitude;
        if (length < 1e-4f) return null;
        axisWorld /= length;
        Vector3 perp = Vector3.zero;
        perp[(axis + 1) % 3] = 1f;
        float radius = b.extents[(axis + 1) % 3] * post.transform.TransformVector(perp).magnitude;

        var go = new GameObject("Nut Point");
        var t = go.transform;
        t.SetParent(slot, false);
        Vector3 up = Mathf.Abs(Vector3.Dot(axisWorld, Vector3.up)) > 0.95f ? Vector3.forward : Vector3.up;
        t.SetPositionAndRotation(root + axisWorld * length * Mathf.Clamp01(nutRestOnPost), Quaternion.LookRotation(axisWorld, up));
        var point = go.AddComponent<NutSlotPoint>();
        point.postRadius = radius;
        point.screwLength = length * (1f - Mathf.Clamp01(nutRestOnPost)) + radius * 0.8f;
        return point;
    }

    /// <summary>World direction of the slot posts (base -> tip), so the box pegs can point the same way.</summary>
    public bool TryGetSlotPostAxis(out Vector3 axis)
    {
        axis = Vector3.zero;
        if (extraSlots == null) return false;
        foreach (var slot in extraSlots)
        {
            var point = EnsureNutPoint(slot != null ? slot.transform : null);
            if (point == null) continue;
            axis = point.transform.forward;
            return true;
        }
        return false;
    }

    private static int MaxAxis(Vector3 v) => v.x >= v.y ? (v.x >= v.z ? 0 : 2) : (v.y >= v.z ? 1 : 2);

    /// <summary>Adds a slot after the last one (same marker art) and slides the row so it stays centred.</summary>
    private void AddSlot()
    {
        var last = extraSlots[extraSlots.Length - 1].transform;
        Vector3 step = Vector3.right * slotSpacing;

        var extraSlot = extraSlotPrefab != null
            ? Instantiate(extraSlotPrefab)
            : new GameObject("Slot " + extraSlots.Length).AddComponent<ExtraSlot>();
        var slot = extraSlot.transform;
        slot.name = "Slot " + extraSlots.Length;
        slot.SetParent(last.parent, false);
        slot.localRotation = last.localRotation;
        slot.localScale = last.localScale;
        slot.localPosition = last.localPosition + step;
        if (extraSlotPrefab == null)
            foreach (Transform child in last)
                if (child.GetComponentInChildren<Bead>(true) == null && child.GetComponent<NutSlotPoint>() == null)   // the marker art, not a parked nut
                    Instantiate(child.gameObject, slot, false).name = child.name;
        EnsureNutPoint(slot);   // before the pop-in scale below

        Array.Resize(ref extraSlots, extraSlots.Length + 1);
        extraSlots[extraSlots.Length - 1] = extraSlot;
        Array.Resize(ref _slotNuts, _slotNuts.Length + 1);

        // keep the row centred: every slot (and the nuts parked in it) moves half a step back
        foreach (var item in extraSlots)
            item.transform.DOLocalMove(item.transform.localPosition - step * 0.5f, 0.35f).SetEase(Ease.OutCubic);
        Vector3 rest = slot.localScale;
        slot.localScale = Vector3.zero;
        slot.DOScale(rest, 0.35f).SetEase(Ease.OutBack).SetDelay(0.1f);
    }
}
