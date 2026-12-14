using System;
using System.Collections;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

public partial class NutsAwayLevelLoader
{
    [Header("Online levels")]
    [SerializeField] private bool syncOnlineLevels = true;
    [SerializeField] private string onlineLevelsUrl = "https://raw.githubusercontent.com/MerdanOnki/nuts-away-editor/main/NutsAwayLevels.json";
    [Min(1)] [SerializeField] private int onlineTimeoutSeconds = 4;
    [Min(10)] [SerializeField] private float onlineRefreshSeconds = 30f;

    public bool IsSyncingLevels { get; private set; }
    public string LevelSyncStatus { get; private set; } = "Bundled levels";
    public event Action<string> LevelSyncChanged;
    public string DownloadedLevelRevision { get; private set; }
    public string AppliedLevelRevision { get; private set; }
    private bool _lastSyncSucceeded;
    private bool _manualSyncRunning;
    private static string _downloadedJson;
    private static string _downloadedUrl;
    private static string _downloadedRevision;
    private static DateTime _lastVerifiedAt;
    private string CachePath => Path.Combine(Application.persistentDataPath, "nuts-away-online-levels.json");

    // Updates are staged for the next scene/level, never replacing a board in progress.
    private IEnumerator PollOnlineLevels()
    {
        while (true)
        {
            yield return new WaitForSecondsRealtime(Mathf.Max(10f, onlineRefreshSeconds));
            yield return SyncOnlineLevels();
        }
    }

    [ContextMenu("Sync online levels (Play Mode)")]
    public void RefreshOnlineLevels()
    {
        if (Application.isPlaying && isActiveAndEnabled && !IsSyncingLevels)
            StartCoroutine(SyncOnlineLevels());
    }

#if UNITY_EDITOR
    public void CancelEditorLevelSync() { IsSyncingLevels = false; }

    public IEnumerator SyncBundledLevelsInEditor(Action<bool, string> completed)
    {
        if (Application.isPlaying || IsSyncingLevels)
        {
            completed(false, "Stop Play Mode before syncing project levels.");
            yield break;
        }
        string path = UnityEditor.AssetDatabase.GetAssetPath(levelsJson);
        if (string.IsNullOrEmpty(path) || !path.StartsWith("Assets/", StringComparison.Ordinal))
        {
            completed(false, "Assign a level JSON file under Assets first.");
            yield break;
        }
        yield return SyncOnlineLevels(true);
        if (!_lastSyncSucceeded || !TryValidateOnlinePack(_downloadedJson, out var fresh, out _))
        {
            completed(false, LevelSyncStatus);
            yield break;
        }
        string temporary = path + ".download";
        try
        {
            File.WriteAllText(temporary, _downloadedJson, new UTF8Encoding(false));
            File.Replace(temporary, path, null);
            UnityEditor.AssetDatabase.ImportAsset(path, UnityEditor.ImportAssetOptions.ForceUpdate);
            levelsJson = UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>(path);
            _pack = fresh;
            AppliedLevelRevision = DownloadedLevelRevision;
            string message = "Project levels synced #" + ShortRevision(AppliedLevelRevision) +
                " — " + fresh.levels.Length + " levels";
            SetSyncStatus(message);
            completed(true, message);
        }
        catch (Exception e) { completed(false, "Could not save project levels: " + e.Message); }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
#endif

    /// <summary>Explicit player action: fetch a fresh pack and rebuild the current board on success.</summary>
    public IEnumerator DownloadAndApplyLevels(Action<bool, string> completed)
    {
        if (_manualSyncRunning)
        {
            completed?.Invoke(false, "Sync already in progress");
            yield break;
        }
        _manualSyncRunning = true;
        try
        {
            while (IsSyncingLevels) yield return null;
            yield return SyncOnlineLevels(true);
            if (!_lastSyncSucceeded)
            {
                completed?.Invoke(false, LevelSyncStatus);
                yield break;
            }
            // Parsing/validation succeeded before replacing the active pack.
            if (!TryValidateOnlinePack(_downloadedJson, out var fresh, out _))
            {
                completed?.Invoke(false, "Downloaded levels could not be applied.");
                yield break;
            }
            _pack = fresh;
            Load(levelIndex);
            if (CurrentLevel == null || !Array.Exists(fresh.levels, level => ReferenceEquals(level, CurrentLevel)))
            {
                completed?.Invoke(false, "Downloaded levels could not be installed.");
                yield break;
            }
            AppliedLevelRevision = DownloadedLevelRevision;
            string message = "Levels synced #" + ShortRevision(AppliedLevelRevision);
            SetSyncStatus(message);
            completed?.Invoke(true, message);
        }
        finally { _manualSyncRunning = false; }
    }
    [NaughtyAttributes.Button]
    private IEnumerator SyncOnlineLevels(bool forceLatest = false)
    {
        _lastSyncSucceeded = false;
        if (IsSyncingLevels || string.IsNullOrWhiteSpace(onlineLevelsUrl)) yield break;
        string apiUrl = GitHubContentsUrl(onlineLevelsUrl);
        // Automatic scene reloads/polling share a verified result for two minutes.
        // An explicit Sync always checks GitHub again, even during this interval.
        if (!forceLatest && apiUrl != null && _downloadedUrl == onlineLevelsUrl &&
            !string.IsNullOrEmpty(_downloadedJson) && (DateTime.UtcNow - _lastVerifiedAt).TotalSeconds < 120)
        {
            DownloadedLevelRevision = _downloadedRevision;
            _lastSyncSucceeded = true;
            yield break;
        }
        IsSyncingLevels = true;
        SetSyncStatus("Checking online levels");
        string source = apiUrl ?? onlineLevelsUrl;
        string separator = source.Contains("?") ? "&" : "?";
        using (var request = UnityWebRequest.Get(source + separator + "sync=" + Guid.NewGuid().ToString("N")))
        {
            request.timeout = Mathf.Max(forceLatest ? 10 : 1, onlineTimeoutSeconds);
            request.SetRequestHeader("Cache-Control", "no-cache");
            if (apiUrl != null) request.SetRequestHeader("Accept", "application/vnd.github+json");
            yield return request.SendWebRequest();
            IsSyncingLevels = false;
            if (request.result != UnityWebRequest.Result.Success)
            {
                SetSyncStatus(request.responseCode == 403 || request.responseCode == 429
                    ? "GitHub request limit reached. Try again later."
                    : "Download failed: using saved or bundled levels");
                yield break;
            }
            string json = request.downloadHandler.text;
            string revision = null;
            if (apiUrl != null)
            {
                try
                {
                    var file = JsonUtility.FromJson<GitHubFile>(json);
                    if (file == null || file.encoding != "base64" || string.IsNullOrEmpty(file.content))
                        throw new Exception("GitHub returned no file content");
                    byte[] bytes = Convert.FromBase64String(file.content);
                    revision = GitBlobRevision(bytes);
                    if (!string.Equals(revision, file.sha, StringComparison.OrdinalIgnoreCase))
                        throw new Exception("download does not match the published revision");
                    json = Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF');
                }
                catch (Exception e)
                {
                    SetSyncStatus("Could not verify published levels: " + e.Message);
                    yield break;
                }
            }
            else revision = GitBlobRevision(Encoding.UTF8.GetBytes(json));
            if (!TryValidateOnlinePack(json, out var candidate, out var error))
            {
                SetSyncStatus("Online levels rejected: " + error);
                Debug.LogWarning("[NutsAway] " + LevelSyncStatus, this);
                yield break;
            }
            _downloadedJson = json;
            _downloadedUrl = onlineLevelsUrl;
            _downloadedRevision = revision;
            DownloadedLevelRevision = revision;
            _lastVerifiedAt = DateTime.UtcNow;
            _lastSyncSucceeded = true;
            try
            {
                // Keep the source with the cache so a different endpoint cannot reuse it.
                string temp = CachePath + ".tmp";
                File.WriteAllText(temp, JsonUtility.ToJson(new OnlineCache { url = onlineLevelsUrl, json = json, revision = revision }));
                if (File.Exists(CachePath)) File.Replace(temp, CachePath, null);
                else File.Move(temp, CachePath);
            }
            catch (Exception e) { Debug.LogWarning("[NutsAway] Level cache: " + e.Message, this); }
            SetSyncStatus("Downloaded #" + ShortRevision(revision) + ": " + candidate.levels.Length + " levels");
        }
    }

    private void SetSyncStatus(string status)
    {
        LevelSyncStatus = status;
        LevelSyncChanged?.Invoke(status);
    }

    [Serializable] private class OnlineCache { public string url; public string json; public string revision; }
    [Serializable] private class GitHubFile { public string sha; public string encoding; public string content; }

    private static string ShortRevision(string revision) => string.IsNullOrEmpty(revision) ? "unknown" : revision.Substring(0, Math.Min(7, revision.Length));

    private static string GitBlobRevision(byte[] content)
    {
        byte[] header = Encoding.UTF8.GetBytes("blob " + content.Length + "\0");
        byte[] blob = new byte[header.Length + content.Length];
        Buffer.BlockCopy(header, 0, blob, 0, header.Length);
        Buffer.BlockCopy(content, 0, blob, header.Length, content.Length);
        using (var hash = SHA1.Create())
            return BitConverter.ToString(hash.ComputeHash(blob)).Replace("-", "").ToLowerInvariant();
    }

    private static string GitHubContentsUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Host != "raw.githubusercontent.com") return null;
        string[] parts = uri.AbsolutePath.Trim('/').Split('/');
        if (parts.Length < 4) return null;
        string path = string.Join("/", parts, 3, parts.Length - 3);
        return "https://api.github.com/repos/" + parts[0] + "/" + parts[1] + "/contents/" + path + "?ref=" + parts[2];
    }

    private bool TryLoadOnlinePack()
    {
        string json = _downloadedUrl == onlineLevelsUrl ? _downloadedJson : null;
        if (string.IsNullOrEmpty(json))
        {
            try
            {
                if (File.Exists(CachePath))
                {
                    var cache = JsonUtility.FromJson<OnlineCache>(File.ReadAllText(CachePath));
                    if (cache != null && cache.url == onlineLevelsUrl)
                    {
                        json = cache.json;
                        DownloadedLevelRevision = cache.revision;
                    }
                }
            }
            catch (Exception e) { Debug.LogWarning("[NutsAway] Ignoring unreadable level cache: " + e.Message, this); }
        }
        if (string.IsNullOrEmpty(json) || !TryValidateOnlinePack(json, out var candidate, out _)) return false;
        _pack = candidate;
        if (_downloadedUrl == onlineLevelsUrl && !string.IsNullOrEmpty(_downloadedRevision))
            DownloadedLevelRevision = _downloadedRevision;
        AppliedLevelRevision = DownloadedLevelRevision;
        return true;
    }

    private static bool TryValidateOnlinePack(string json, out LevelPack pack, out string error)
    {
        pack = null;
        error = null;
        try
        {
            if (string.IsNullOrWhiteSpace(json) || json.Length > 8 * 1024 * 1024) throw new Exception("empty or oversized JSON");
            var candidate = ParsePack(json);
            if (candidate.levels.Length == 0) throw new Exception("no levels");
            foreach (var level in candidate.levels)
            {
                if (level.pipes.Length == 0 || level.queue.Length == 0) throw new Exception("level " + level.id + " has no pipes or queue");
                foreach (var color in level.queue)
                    if (color < 0 || color >= DefaultColors.Length) throw new Exception("invalid box color");
                foreach (var pipe in level.pipes)
                {
                    if (string.IsNullOrWhiteSpace(pipe.d) || pipe.nuts.Length == 0) throw new Exception("invalid pipe in level " + level.id);
                    if (SvgPath.Sample(pipe.d, 4f).Count < 2) throw new Exception("invalid pipe path");
                    foreach (var color in pipe.nuts)
                        if (color < 0 || color >= DefaultColors.Length) throw new Exception("invalid nut color");
                    if (pipe.pos != null)
                    {
                        if (pipe.pos.Length != pipe.nuts.Length) throw new Exception("nut position count mismatch");
                        foreach (float position in pipe.pos)
                            if (float.IsNaN(position) || float.IsInfinity(position) || position < 0f || position > 1f) throw new Exception("invalid nut position");
                    }
                    foreach (int hidden in pipe.hidden)
                        if (hidden < 0 || hidden >= pipe.nuts.Length) throw new Exception("invalid hidden nut index");
                }
            }
            pack = candidate;
            return true;
        }
        catch (Exception e) { error = e.Message; return false; }
    }
}
