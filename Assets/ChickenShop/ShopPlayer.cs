using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(CharacterController))]
public sealed class ShopPlayer : MonoBehaviour
{
    public Camera view;
    public ChickenShopGame game;
    private float pitch;
    private CharacterController controller;
    private bool cursorWasLocked;

    void Awake()
    {
        controller = GetComponent<CharacterController>();
        pitch = Mathf.DeltaAngle(0, view.transform.localEulerAngles.x);
    }

    void Update()
    {
        var keys = Keyboard.current;
        var mouse = Mouse.current;
        if (keys == null) return;
        if (game.PosOpen)
        {
            if (keys.escapeKey.wasPressedThisFrame) game.ClosePos();
            else if (mouse != null)
            {
                bool remove = mouse.rightButton.wasPressedThisFrame;
                if (remove || mouse.leftButton.wasPressedThisFrame)
                    game.ClickPos(mouse.position.ReadValue(), remove);
            }
            if (!game.PosOpen) SetCursor(cursorWasLocked);
            return;
        }

        int tabletDirection = (keys.downArrowKey.wasPressedThisFrame ? 1 : 0) -
            (keys.upArrowKey.wasPressedThisFrame ? 1 : 0);
        bool tabletWasOpen = game.TabletOpen;
        bool handledTablet = game.HandleTabletInput(keys.tabKey.wasPressedThisFrame, keys.escapeKey.wasPressedThisFrame,
                keys.digit1Key.wasPressedThisFrame, keys.digit2Key.wasPressedThisFrame, tabletDirection,
                keys.enterKey.wasPressedThisFrame || keys.numpadEnterKey.wasPressedThisFrame);
        if (tabletWasOpen && game.TabletOpen && mouse != null && mouse.leftButton.wasPressedThisFrame)
            game.ClickTablet(mouse.position.ReadValue());

        if (!tabletWasOpen && game.TabletOpen)
        {
            cursorWasLocked = Cursor.lockState == CursorLockMode.Locked;
            SetCursor(false);
        }
        else if (tabletWasOpen && !game.TabletOpen) SetCursor(cursorWasLocked);

        if (handledTablet) return;
        if (mouse == null) return;

        if (keys.escapeKey.wasPressedThisFrame) SetCursor(false);
        if (mouse.leftButton.wasPressedThisFrame) SetCursor(true);
        if (Cursor.lockState != CursorLockMode.Locked) return;

        Vector2 look = mouse.delta.ReadValue() * 0.11f;
        transform.Rotate(0, look.x, 0);
        pitch = Mathf.Clamp(pitch - look.y, -80, 80);
        view.transform.localRotation = Quaternion.Euler(pitch, 0, 0);

        float x = (keys.dKey.isPressed ? 1 : 0) - (keys.aKey.isPressed ? 1 : 0);
        float z = (keys.wKey.isPressed ? 1 : 0) - (keys.sKey.isPressed ? 1 : 0);
        Vector3 move = Vector3.ClampMagnitude(transform.right * x + transform.forward * z, 1);
        controller.Move((move * 4.2f + Vector3.down * 5f) * Time.deltaTime);

        ShopStation station = null;
        Vector3? interactionPoint = null;
        if (Physics.Raycast(view.transform.position, view.transform.forward, out var hit, 3f))
        {
            station = hit.collider.GetComponentInParent<ShopStation>();
            interactionPoint = hit.point;
        }

        game.Hover(station);
        if (keys.eKey.wasPressedThisFrame) game.Interact(station, interactionPoint);
        if (game.PosOpen)
        {
            cursorWasLocked = Cursor.lockState == CursorLockMode.Locked;
            SetCursor(false);
            return;
        }
        if (keys.qKey.wasPressedThisFrame) game.Alternate(station);
        if (keys.rKey.wasPressedThisFrame) game.Third(station);
    }

    void Start() => SetCursor(true);

    private static void SetCursor(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }
}

