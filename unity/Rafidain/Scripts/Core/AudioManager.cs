using System.Collections;
using UnityEngine;

namespace Rafidain
{
    /// <summary>
    /// Plays the game's sounds: one-shots in 3D space, the wind bed on the camera,
    /// and the guardian drone that fades in when a boss engages.
    /// Clips are generated and assigned by the scene builders.
    /// </summary>
    public class AudioManager : MonoBehaviour
    {
        public static AudioManager Instance { get; private set; }

        public AudioClip swing, hit, block, step, roll, pickup, death, wind, boss, parry;

        /// <summary>Several real recordings of one sound: a random one plays each time (key = the clip assigned above).</summary>
        [System.Serializable]
        public class ClipSet { public AudioClip key; public AudioClip[] clips; }
        public System.Collections.Generic.List<ClipSet> variations = new System.Collections.Generic.List<ClipSet>();

        static AudioClip Vary(AudioClip clip)
        {
            if (clip == null || Instance == null) return clip;
            foreach (var set in Instance.variations)
                if (set != null && set.key == clip && set.clips != null && set.clips.Length > 0)
                    return set.clips[Random.Range(0, set.clips.Length)];
            return clip;
        }
        [Range(0f, 1f)] public float masterVolume = 1f;

        [Header("Music (real tracks from Assets/Rafidain/Sounds/music_*)")]
        public AudioClip[] exploreMusic = new AudioClip[0];
        public AudioClip[] bossTracks = new AudioClip[0];
        public AudioClip[] titleMusic = new AudioClip[0];
        public static float MusicVolume
        {
            get => PlayerPrefs.GetFloat("rafidain_music", 0.55f);
            set { PlayerPrefs.SetFloat("rafidain_music", Mathf.Clamp01(value)); if (Instance != null) Instance.RefreshMusicVolume(); }
        }
        AudioSource musicA, musicB;
        bool musicOnA = true, inBoss;
        float musicLevel = 1f;
        int lastExplore = -1;
        Coroutine musicFade;

        AudioSource windSource, bossSource, uiSource;
        Coroutine bossFade;

        void Awake()
        {
            Instance = this;
            masterVolume = PlayerPrefs.GetFloat("rafidain_volume", 1f);
            uiSource = gameObject.AddComponent<AudioSource>();
            uiSource.spatialBlend = 0f;
            bossSource = gameObject.AddComponent<AudioSource>();
            bossSource.clip = boss;
            bossSource.loop = true;
            bossSource.spatialBlend = 0f;
            bossSource.volume = 0f;
            musicA = gameObject.AddComponent<AudioSource>();
            musicB = gameObject.AddComponent<AudioSource>();
            foreach (var m in new[] { musicA, musicB }) { m.spatialBlend = 0f; m.volume = 0f; m.playOnAwake = false; }
        }

        // ---------------------------------------------------------------- music

        bool InTitle => FindAnyObjectByType<TitleScreen>() != null;

        void StartMusic()
        {
            var list = InTitle && titleMusic.Length > 0 ? titleMusic : exploreMusic;
            if (list.Length > 0) PlayTrack(PickExplore(list), loop: InTitle);
        }

        AudioClip PickExplore(AudioClip[] list)
        {
            if (list.Length == 1) return list[0];
            int i;
            do i = Random.Range(0, list.Length); while (i == lastExplore);
            lastExplore = i;
            return list[i];
        }

        void PlayTrack(AudioClip clip, bool loop)
        {
            if (clip == null) return;
            var from = musicOnA ? musicA : musicB;
            var to = musicOnA ? musicB : musicA;
            musicOnA = !musicOnA;
            to.clip = clip;
            to.loop = loop;
            to.volume = 0f;
            to.Play();
            if (musicFade != null) StopCoroutine(musicFade);
            musicFade = StartCoroutine(CrossFade(from, to, 3f));
        }

        IEnumerator CrossFade(AudioSource from, AudioSource to, float seconds)
        {
            float startFrom = from.volume;
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                float k = t / seconds;
                to.volume = Mathf.Lerp(0f, MusicVolume * musicLevel, k);
                from.volume = Mathf.Lerp(startFrom, 0f, k);
                yield return null;
            }
            to.volume = MusicVolume * musicLevel;
            from.Stop();
            from.volume = 0f;
            musicFade = null;
        }

        void RefreshMusicVolume()
        {
            var cur = musicOnA ? musicB : musicA;   // the one that faded in last
            if (cur != null && cur.isPlaying) cur.volume = MusicVolume * musicLevel;
        }

        void Update()
        {
            // when an exploration track ends, the next one starts (never the same twice in a row)
            if (inBoss || exploreMusic.Length == 0 || InTitle) return;
            var cur = musicOnA ? musicB : musicA;
            if (cur != null && cur.clip != null && !cur.loop && cur.isPlaying && cur.time > cur.clip.length - 3.2f && musicFade == null)
                PlayTrack(PickExplore(exploreMusic), loop: false);
        }

        void Start()
        {
            StartMusic();
            if (wind != null && Camera.main != null)
            {
                windSource = Camera.main.gameObject.AddComponent<AudioSource>();
                windSource.clip = wind;
                windSource.loop = true;
                windSource.spatialBlend = 0f;
                windSource.volume = 0.35f * masterVolume;
                windSource.Play();
            }
            AudioListener.volume = masterVolume;
        }

        public static void At(AudioClip clip, Vector3 pos, float volume = 1f, float pitchJitter = 0.08f)
        {
            clip = Vary(clip);
            if (clip == null) return;
            var go = new GameObject("SFX");
            go.transform.position = pos;
            var src = go.AddComponent<AudioSource>();
            src.clip = clip;
            src.spatialBlend = 1f;
            src.minDistance = 2f;
            src.maxDistance = 40f;
            src.rolloffMode = AudioRolloffMode.Linear;
            src.volume = volume;
            src.pitch = 1f + Random.Range(-pitchJitter, pitchJitter);
            src.Play();
            Destroy(go, clip.length / Mathf.Max(0.1f, src.pitch) + 0.1f);
        }

        public void Ui(AudioClip clip, float volume = 1f)
        {
            clip = Vary(clip);
            if (clip != null) uiSource.PlayOneShot(clip, volume);
        }

        public void BossMusic(bool on)
        {
            // real boss tracks win over the generated drone
            if (bossTracks.Length > 0)
            {
                if (on == inBoss) return;
                inBoss = on;
                if (on) PlayTrack(bossTracks[Random.Range(0, bossTracks.Length)], loop: true);
                else if (exploreMusic.Length > 0) PlayTrack(PickExplore(exploreMusic), loop: false);
                else { var cur = musicOnA ? musicB : musicA; if (musicFade != null) StopCoroutine(musicFade); musicFade = StartCoroutine(CrossFade(cur, musicOnA ? musicA : musicB, 2f)); }
                return;
            }
            inBoss = on;
            if (exploreMusic.Length > 0)
            {
                // duck the exploration music under the drone
                musicLevel = on ? 0.25f : 1f;
                RefreshMusicVolume();
            }
            if (boss == null) return;
            if (bossFade != null) StopCoroutine(bossFade);
            bossFade = StartCoroutine(FadeBoss(on ? 0.75f : 0f));
        }

        IEnumerator FadeBoss(float target)
        {
            if (target > 0f && !bossSource.isPlaying) bossSource.Play();
            while (!Mathf.Approximately(bossSource.volume, target))
            {
                bossSource.volume = Mathf.MoveTowards(bossSource.volume, target, Time.unscaledDeltaTime * 0.5f);
                yield return null;
            }
            if (target <= 0f) bossSource.Stop();
        }
    }
}
