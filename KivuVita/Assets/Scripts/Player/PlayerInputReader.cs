using UnityEngine;
using UnityEngine.InputSystem;

namespace KivuVita.Player
{
    /// <summary>
    /// Reads all player input for KivuVita.
    /// Bindings are created in code, so the project does not need an Input Actions asset yet.
    /// Other systems read the public properties; nothing else should talk to the keyboard directly.
    /// Keyboard/mouse and gamepad are both supported.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class PlayerInputReader : MonoBehaviour
    {
        [Header("Look")]
        [Tooltip("Degrees of rotation per pixel of mouse movement.")]
        [SerializeField] private float mouseSensitivity = 0.1f;
        [Tooltip("Degrees per second at full right-stick deflection.")]
        [SerializeField] private float gamepadLookSpeed = 140f;
        [SerializeField] private bool invertY = false;

        [Header("Cursor")]
        [SerializeField] private bool lockCursorOnStart = true;

        private InputAction move;
        private InputAction lookMouse;
        private InputAction lookStick;
        private InputAction jump;
        private InputAction sprint;
        private InputAction crouch;
        private InputAction interact;
        private InputAction toggleView;
        private InputAction releaseCursor;
        private InputAction captureCursor;
        private InputAction flashlight;
        private InputAction inventoryToggle;
        private InputAction mapToggle;

        private bool gameplayEnabled = true;
        private bool uiMode;

        /// <summary>Movement input, x = strafe, y = forward. Length 0..1.</summary>
        public Vector2 Move => gameplayEnabled ? move.ReadValue<Vector2>() : Vector2.zero;

        /// <summary>Look rotation for this frame, in degrees (x = yaw, y = pitch up).</summary>
        public Vector2 LookDelta { get; private set; }

        public bool SprintHeld => gameplayEnabled && sprint.IsPressed();
        public bool JumpPressed => gameplayEnabled && jump.WasPressedThisFrame();
        public bool CrouchPressed => gameplayEnabled && crouch.WasPressedThisFrame();
        public bool InteractPressed => gameplayEnabled && CursorLocked && interact.WasPressedThisFrame();
        public bool ToggleViewPressed => gameplayEnabled && toggleView.WasPressedThisFrame();
        public bool FlashlightPressed => gameplayEnabled && flashlight.WasPressedThisFrame();

        /// <summary>Works even while a menu is open, so the same key can close it.</summary>
        public bool InventoryTogglePressed => inventoryToggle.WasPressedThisFrame();
        public bool MapTogglePressed => mapToggle != null && mapToggle.WasPressedThisFrame();

        /// <summary>True while a menu (inventory, later pause/dialogue) has the mouse.</summary>
        public bool UiMode => uiMode;
        public float MouseSensitivity { get => mouseSensitivity; set => mouseSensitivity = value; }
        public float GamepadLookSpeed { get => gamepadLookSpeed; set => gamepadLookSpeed = value; }
        public bool InvertY { get => invertY; set => invertY = value; }
        /// <summary>The pause menu owns Escape: it no longer just frees the mouse.</summary>
        public static bool PauseMenuOwnsEscape { get; set; }

        /// <summary>Actions the player can rebind in Settings (localization key, action).</summary>
        public (string key, InputAction action)[] Rebindable => new[]
        {
            ("bind.jump", jump), ("bind.sprint", sprint), ("bind.crouch", crouch), ("bind.interact", interact),
            ("bind.view", toggleView), ("bind.flashlight", flashlight), ("bind.inventory", inventoryToggle), ("bind.map", mapToggle),
        };

        public void SaveBindings()
        {
            foreach (var (key, action) in Rebindable) PlayerPrefs.SetString("bind_" + key, action.SaveBindingOverridesAsJson());
            PlayerPrefs.Save();
        }

        public void ResetBindings()
        {
            foreach (var (key, action) in Rebindable) { action.RemoveAllBindingOverrides(); PlayerPrefs.DeleteKey("bind_" + key); }
        }

        public bool CursorLocked => Cursor.lockState == CursorLockMode.Locked;
        public bool GameplayEnabled => gameplayEnabled;

        private void Awake()
        {
            CreateActions();
            foreach (var (key, action) in Rebindable)
            {
                string json = PlayerPrefs.GetString("bind_" + key, "");
                if (!string.IsNullOrEmpty(json)) action.LoadBindingOverridesFromJson(json);
            }
        }

        private void OnEnable()
        {
            SetActionsEnabled(true);
        }

        private void OnDisable()
        {
            SetActionsEnabled(false);
        }

        private void OnDestroy()
        {
            foreach (InputAction action in AllActions())
            {
                action?.Dispose();
            }
        }

        private void Start()
        {
            if (lockCursorOnStart)
            {
                SetCursorLocked(true);
            }
        }

        private void Update()
        {
            // Escape frees the mouse; clicking in the game window captures it again.
            if (!uiMode && !PauseMenuOwnsEscape)
            {
                if (releaseCursor.WasPressedThisFrame())
                {
                    SetCursorLocked(false);
                }
                else if (!CursorLocked && captureCursor.WasPressedThisFrame())
                {
                    SetCursorLocked(true);
                }
            }

            Vector2 look = Vector2.zero;
            if (gameplayEnabled)
            {
                if (CursorLocked)
                {
                    look += lookMouse.ReadValue<Vector2>() * mouseSensitivity;
                }
                look += lookStick.ReadValue<Vector2>() * (gamepadLookSpeed * Time.deltaTime);
                if (invertY)
                {
                    look.y = -look.y;
                }
            }
            LookDelta = look;
        }

        /// <summary>
        /// Turns gameplay input on or off, for example during cutscenes or dialogue.
        /// Cursor handling keeps working.
        /// </summary>
        public void SetGameplayInputEnabled(bool enabled)
        {
            gameplayEnabled = enabled;
            if (!enabled)
            {
                LookDelta = Vector2.zero;
            }
        }

        /// <summary>
        /// Opens or closes "menu mode": frees the mouse for clicking UI and stops gameplay input.
        /// </summary>
        public void SetUiMode(bool open)
        {
            uiMode = open;
            SetGameplayInputEnabled(!open);
            SetCursorLocked(!open);
        }

        /// <summary>True on the frame Escape is pressed. Menus use it to close.</summary>
        public bool BackPressed => releaseCursor.WasPressedThisFrame();

        public void SetCursorLocked(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        private void CreateActions()
        {
            move = new InputAction("Move", InputActionType.Value, expectedControlType: "Vector2");
            move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w")
                .With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a")
                .With("Right", "<Keyboard>/d");
            move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/upArrow")
                .With("Down", "<Keyboard>/downArrow")
                .With("Left", "<Keyboard>/leftArrow")
                .With("Right", "<Keyboard>/rightArrow");
            move.AddBinding("<Gamepad>/leftStick");

            lookMouse = new InputAction("LookMouse", InputActionType.PassThrough, "<Mouse>/delta", expectedControlType: "Vector2");
            lookStick = new InputAction("LookStick", InputActionType.Value, "<Gamepad>/rightStick", expectedControlType: "Vector2");

            jump = new InputAction("Jump", InputActionType.Button, "<Keyboard>/space");
            jump.AddBinding("<Gamepad>/buttonSouth");

            sprint = new InputAction("Sprint", InputActionType.Button, "<Keyboard>/leftShift");
            sprint.AddBinding("<Gamepad>/leftStickPress");

            crouch = new InputAction("Crouch", InputActionType.Button, "<Keyboard>/c");
            crouch.AddBinding("<Keyboard>/leftCtrl");
            crouch.AddBinding("<Gamepad>/buttonEast");

            interact = new InputAction("Interact", InputActionType.Button, "<Keyboard>/e");
            interact.AddBinding("<Gamepad>/buttonWest");

            toggleView = new InputAction("ToggleView", InputActionType.Button, "<Keyboard>/v");
            toggleView.AddBinding("<Gamepad>/rightStickPress");

            releaseCursor = new InputAction("ReleaseCursor", InputActionType.Button, "<Keyboard>/escape");
            releaseCursor.AddBinding("<Gamepad>/start");
            captureCursor = new InputAction("CaptureCursor", InputActionType.Button, "<Mouse>/leftButton");

            flashlight = new InputAction("Flashlight", InputActionType.Button, "<Keyboard>/f");
            flashlight.AddBinding("<Gamepad>/dpad/up");

            inventoryToggle = new InputAction("Inventory", InputActionType.Button, "<Keyboard>/tab");
            inventoryToggle.AddBinding("<Keyboard>/i");
            inventoryToggle.AddBinding("<Gamepad>/select");

            mapToggle = new InputAction("Map", InputActionType.Button, "<Keyboard>/m");
            mapToggle.AddBinding("<Gamepad>/dpad/right");
        }

        private void SetActionsEnabled(bool enabled)
        {
            foreach (InputAction action in AllActions())
            {
                if (action == null) continue;
                if (enabled) action.Enable();
                else action.Disable();
            }
        }

        private InputAction[] AllActions()
        {
            return new[] { move, lookMouse, lookStick, jump, sprint, crouch, interact, toggleView, releaseCursor, captureCursor, flashlight, inventoryToggle, mapToggle };
        }
    }
}
