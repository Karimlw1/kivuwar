using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using KivuVita.Cameras;
using KivuVita.Items;
using KivuVita.Player;
using KivuVita.Survival;
using KivuVita.UI;

namespace KivuVita.Saving
{
    [Serializable]
    public class SlotSave
    {
        public int index;
        public string itemId;
        public int count;
    }

    [Serializable]
    public class SaveData
    {
        public int version = 1;
        public string scene;
        public string savedAt;
        public float posX, posY, posZ, yaw;
        public float health, food, water, stamina;
        public float timeOfDay = -1f;
        public int weather = -1;
        public List<string> storyFlags = new List<string>();
        public string objective;
        public string objectiveTarget;
        public List<SlotSave> slots = new List<SlotSave>();
        public List<string> collectedPickups = new List<string>();
        public int cash = -1;
        public int witnessedKills, witnessedAssaults;
    }

    /// <summary>
    /// Saves and loads the game as a JSON file in the player's save folder.
    /// Loading reloads the scene, then puts the player, stats and inventory back,
    /// and removes pickups that were already taken.
    /// F5 = quick save, F9 = load (for testing). Checkpoints call Save() automatically.
    /// </summary>
    public class SaveManager : MonoBehaviour
    {
        public static SaveManager Instance { get; private set; }

        [SerializeField] private PlayerMotor motor;
        [SerializeField] private CameraModeController cameraController;
        [SerializeField] private Health health;
        [SerializeField] private SurvivalNeeds needs;
        [SerializeField] private Stamina stamina;
        [SerializeField] private Inventory inventory;
        [SerializeField] private bool enableDebugKeys = true;

        private const string FileName = "kivuvita_save.json";
        private static bool loadPending;
        /// <summary>True while a scene is loading to restore a save (story scripts then skip their new-game setup).</summary>
        public static bool IsLoadingSave => loadPending;

        private readonly HashSet<string> collected = new HashSet<string>();

        public static string FilePath => Path.Combine(Application.persistentDataPath, FileName);
        public static bool HasSave => File.Exists(FilePath);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            loadPending = false;
            Instance = null;
        }

        private void Awake()
        {
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Start()
        {
            if (!loadPending) return;
            loadPending = false;

            SaveData data = Read();
            if (data != null) Apply(data);
        }

        private void Update()
        {
            if (!enableDebugKeys) return;
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return;

            if (keyboard.f5Key.wasPressedThisFrame) Save(true);
            if (keyboard.f9Key.wasPressedThisFrame) LoadGame();
        }

        public void MarkCollected(string pickupId)
        {
            if (!string.IsNullOrEmpty(pickupId)) collected.Add(pickupId);
        }

        public void Save(bool announce)
        {
            if (health != null && health.IsDead) return; // never save a dead player

            var data = new SaveData
            {
                scene = SceneManager.GetActiveScene().name,
                savedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                collectedPickups = new List<string>(collected)
            };

            if (motor != null)
            {
                Vector3 p = motor.transform.position;
                data.posX = p.x;
                data.posY = p.y;
                data.posZ = p.z;
                data.yaw = cameraController != null ? cameraController.Yaw : motor.transform.eulerAngles.y;
            }

            if (health != null) data.health = health.Current;
            if (needs != null)
            {
                data.food = needs.Food;
                data.water = needs.Water;
            }
            if (stamina != null) data.stamina = stamina.Current;
            if (KivuVita.World.TimeOfDay.Instance != null) data.timeOfDay = KivuVita.World.TimeOfDay.Instance.Hour;
            if (KivuVita.World.WeatherController.Instance != null) data.weather = (int)KivuVita.World.WeatherController.Instance.Current;
            data.storyFlags = KivuVita.Story.StoryFlags.All();
            if (KivuVita.Economy.Wallet.Instance != null) data.cash = KivuVita.Economy.Wallet.Instance.Cash;
            data.witnessedKills = KivuVita.Combat.PlayerRep.WitnessedKills;
            data.witnessedAssaults = KivuVita.Combat.PlayerRep.WitnessedAssaults;
            data.objective = KivuVita.Story.ObjectiveManager.Instance.CurrentId;
            data.objectiveTarget = KivuVita.Story.ObjectiveManager.Instance.TargetName;

            if (inventory != null)
            {
                for (int i = 0; i < inventory.SlotCount; i++)
                {
                    ItemStack s = inventory.GetSlot(i);
                    if (s == null || s.IsEmpty) continue;
                    data.slots.Add(new SlotSave { index = i, itemId = s.item.id, count = s.count });
                }
            }

            try
            {
                File.WriteAllText(FilePath, JsonUtility.ToJson(data, true));
                if (announce) HudMessages.Show("msg.saved");
            }
            catch (Exception e)
            {
                Debug.LogError($"[KivuVita] Could not save: {e.Message}");
                HudMessages.Show("msg.save_failed");
            }
        }

        /// <summary>Raised after ReloadInPlace put the last save back (story scripts reset their own state).</summary>
        public static event Action Restored;

        /// <summary>
        /// Back to the last checkpoint without reloading the scene (a reload takes half a minute in a scene this
        /// big): position, health, needs, time, weather, story flags, objective, money and inventory come back.
        /// Falls back to a full reload if the save is from another scene.
        /// </summary>
        public void ReloadInPlace()
        {
            SaveData data = Read();
            if (data == null) { RestartScene(); return; }
            if (!string.IsNullOrEmpty(data.scene) && data.scene != SceneManager.GetActiveScene().name) { LoadGame(); return; }
            if (data.health < 30f) data.health = 30f;           // never come back at death's door
            Apply(data);
            Restored?.Invoke();
        }

        /// <summary>Reloads the scene and restores the last save.</summary>
        public void LoadGame()
        {
            if (!HasSave)
            {
                HudMessages.Show("msg.no_save");
                return;
            }

            SaveData data = Read();
            string scene = data != null && !string.IsNullOrEmpty(data.scene) ? data.scene : SceneManager.GetActiveScene().name;
            loadPending = true;
            SceneManager.LoadScene(scene);
        }

        /// <summary>Restarts the current scene from the beginning, ignoring saves.</summary>
        public void RestartScene()
        {
            loadPending = false;
            SceneManager.LoadScene(SceneManager.GetActiveScene().name);
        }

        private static SaveData Read()
        {
            try
            {
                return HasSave ? JsonUtility.FromJson<SaveData>(File.ReadAllText(FilePath)) : null;
            }
            catch (Exception e)
            {
                Debug.LogError($"[KivuVita] Could not read save: {e.Message}");
                return null;
            }
        }

        private void Apply(SaveData data)
        {
            if (data.timeOfDay >= 0f && KivuVita.World.TimeOfDay.Instance != null)
                KivuVita.World.TimeOfDay.Instance.SetTime(data.timeOfDay);
            KivuVita.Story.StoryFlags.Load(data.storyFlags);
            if (data.cash >= 0 && KivuVita.Economy.Wallet.Instance != null) KivuVita.Economy.Wallet.Instance.SetCash(data.cash);
            KivuVita.Combat.PlayerRep.Load(data.witnessedKills, data.witnessedAssaults);
            KivuVita.Story.StoryFlags.Set("loaded_from_save");
            if (!string.IsNullOrEmpty(data.objective)) KivuVita.Story.ObjectiveManager.Instance.Set(data.objective, data.objectiveTarget);
            if (data.weather >= 0 && KivuVita.World.WeatherController.Instance != null)
                KivuVita.World.WeatherController.Instance.SetWeather((KivuVita.World.WeatherType)data.weather, 0f);

            // Pickups already taken.
            collected.Clear();
            foreach (string id in data.collectedPickups) collected.Add(id);
            foreach (ItemPickup pickup in FindObjectsByType<ItemPickup>(FindObjectsSortMode.None))
            {
                if (!string.IsNullOrEmpty(pickup.UniqueId) && collected.Contains(pickup.UniqueId))
                {
                    Destroy(pickup.gameObject);
                }
            }

            // Inventory.
            if (inventory != null)
            {
                var lookup = new Dictionary<string, ItemDefinition>();
                foreach (ItemDefinition def in Resources.LoadAll<ItemDefinition>("Items"))
                {
                    if (!string.IsNullOrEmpty(def.id)) lookup[def.id] = def;
                }

                inventory.Clear();
                foreach (SlotSave slot in data.slots)
                {
                    if (lookup.TryGetValue(slot.itemId, out ItemDefinition def))
                    {
                        inventory.SetSlot(slot.index, def, slot.count);
                    }
                    else
                    {
                        Debug.LogWarning($"[KivuVita] Saved item '{slot.itemId}' no longer exists.");
                    }
                }
            }

            // Stats.
            if (health != null) health.SetCurrent(data.health);
            if (needs != null) needs.SetValues(data.food, data.water);
            if (stamina != null) stamina.SetCurrent(data.stamina);

            // Position.
            if (motor != null)
            {
                motor.Teleport(new Vector3(data.posX, data.posY, data.posZ), data.yaw);
            }

            HudMessages.Show("msg.loaded");
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRestored() => Restored = null;
    }
}
