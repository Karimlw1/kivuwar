using UnityEngine;
using UnityEngine.Rendering.Universal;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

// Keeps only the tiles near the target switched on.
public class GomaStreamer : MonoBehaviour
{
    public GameObject[] tiles;
    public Vector2[] centres;
    public float tileSize = 250f;
    public float viewDistance = 350f;
    public Transform target;
    public bool testFly = true;   // turn off when Lwano is the target

    public bool showFps = true;   // F3 shows or hides it
    float timer, frame = 0.016f;

    void Update()
    {
        if (target == null) return;
        if (testFly) Fly();
#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null && Keyboard.current.f3Key.wasPressedThisFrame) showFps = !showFps;
#else
        if (Input.GetKeyDown(KeyCode.F3)) showFps = !showFps;
#endif
        frame = Mathf.Lerp(frame, Time.unscaledDeltaTime, 0.05f);

        timer -= Time.unscaledDeltaTime;
        if (timer > 0) return;
        timer = 0.5f;

        // Daylight fill, so walls facing away from the sun are not black
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.65f, 0.67f, 0.72f);

        // Post-processing off in Goma: brighter picture and cheaper on integrated graphics
        var view = UnityEngine.Camera.main;
        if (view != null) view.GetUniversalAdditionalCameraData().renderPostProcessing = false;

        Vector2 p = new Vector2(target.position.x, target.position.z);
        float half = tileSize / 2f;
        for (int i = 0; i < tiles.Length; i++)
        {
            Vector2 d = p - centres[i];
            float dx = Mathf.Max(Mathf.Abs(d.x) - half, 0);
            float dz = Mathf.Max(Mathf.Abs(d.y) - half, 0);
            bool on = dx * dx + dz * dz < viewDistance * viewDistance;
            if (tiles[i].activeSelf != on) tiles[i].SetActive(on);
        }
    }

    void Fly()
    {
        float move = 0, turn = 0;
        bool fast = false;
#if ENABLE_INPUT_SYSTEM
        var k = Keyboard.current;
        if (k == null) return;
        if (k.wKey.isPressed) move += 1;
        if (k.sKey.isPressed) move -= 1;
        if (k.dKey.isPressed) turn += 1;
        if (k.aKey.isPressed) turn -= 1;
        fast = k.leftShiftKey.isPressed;
#else
        move = Input.GetAxisRaw("Vertical");
        turn = Input.GetAxisRaw("Horizontal");
        fast = Input.GetKey(KeyCode.LeftShift);
#endif
        target.Rotate(0, turn * 80f * Time.deltaTime, 0, Space.World);
        target.position += target.forward * move * (fast ? 25f : 6f) * Time.deltaTime;
    }

    void OnGUI()
    {
        if (showFps) GUI.Label(new Rect(10, 10, 200, 25), "FPS " + Mathf.RoundToInt(1f / frame));
    }
}