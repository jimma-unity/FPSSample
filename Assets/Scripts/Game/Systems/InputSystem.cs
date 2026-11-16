using UnityEngine;

public class InputSystem
{
    // TODO: these should be put in some global setting
    public static Vector2 s_JoystickLookSensitivity = new  (90.0f, 60.0f);
    // Input System mouse delta is in pixels; 0.1 matches the old Input Manager "Mouse X/Y" axis scale
    public static float s_MouseDeltaScale = 0.1f;

    static float maxMoveYaw;
    static float maxMoveMagnitude;

    private InputSystem_Actions _actions;
    private InputSystem_Actions.PlayerActions _playerActions;

    public InputSystem()
    {
        _actions = new();
        _actions.Enable();
        _playerActions = _actions.Player;
    }

    public void Shutdown()
    {
        _actions.Disable();
    }

    public void AccumulateInput(ref UserCommand command, float deltaTime)
    {
        // To accumulate move we store the input with max magnitude and uses that
        bool unblocked = Game.Input.IsNotBlocked();
        Vector2 moveInput = unblocked ? _playerActions.Move.ReadValue<Vector2>() : Vector2.zero;
        float angle = Vector2.Angle(Vector2.up, moveInput);
        if (moveInput.x < 0)
            angle = 360 - angle;
        float magnitude = Mathf.Clamp(moveInput.magnitude, 0, 1);       
        if (magnitude > maxMoveMagnitude)
        {
            maxMoveYaw = angle;
            maxMoveMagnitude = magnitude;
        }
        command.moveYaw = maxMoveYaw;
        command.moveMagnitude = maxMoveMagnitude;

        float invertY = Game.configInvertY.IntValue > 0 ? -1.0f : 1.0f;

        Vector2 deltaAimPos = new Vector2(0, 0);
        // Mouse delta is already movement since last frame, so it must not be scaled by deltaTime.
        // deltaTime == 0 is used by ResetInput to ignore mouse movement for that call.
        if (deltaTime > 0.0f)
            deltaAimPos += s_MouseDeltaScale * _playerActions.AimMouse.ReadValue<Vector2>();
        deltaAimPos += deltaTime * s_JoystickLookSensitivity * _playerActions.AimStick.ReadValue<Vector2>();
        deltaAimPos.y *= invertY;

        command.lookYaw += deltaAimPos.x * Game.configMouseSensitivity.FloatValue;
        command.lookYaw = command.lookYaw % 360;
        while (command.lookYaw < 0.0f) command.lookYaw += 360.0f;

        command.lookPitch += deltaAimPos.y * Game.configMouseSensitivity.FloatValue;
        command.lookPitch = Mathf.Clamp(command.lookPitch, 0, 180);
        command.buttons.Or(UserCommand.Button.Jump, unblocked && _playerActions.Jump.WasPressedThisFrame()); 
        command.buttons.Or(UserCommand.Button.Boost,unblocked && _playerActions.Boost.IsPressed());
        command.buttons.Or(UserCommand.Button.PrimaryFire, unblocked && _playerActions.PrimaryFire.IsPressed());
        command.buttons.Or(UserCommand.Button.SecondaryFire, unblocked && _playerActions.SecondaryFire.WasPressedThisFrame());
        command.buttons.Or(UserCommand.Button.Ability1, unblocked && _playerActions.Sprint.IsPressed());
        //command.buttons.Or(UserCommand.Button.Ability2, Game.Input.GetKey(KeyCode.E));
        //command.buttons.Or(UserCommand.Button.Ability3, Game.Input.GetKey(KeyCode.Q));
        command.buttons.Or(UserCommand.Button.Reload, unblocked && _playerActions.Reload.WasPressedThisFrame());
        command.buttons.Or(UserCommand.Button.Melee, unblocked && _playerActions.Melee.WasPressedThisFrame());
        command.buttons.Or(UserCommand.Button.Use, _playerActions.Use.WasPressedThisFrame());

        command.emote = unblocked && _playerActions.EmoteVictory.WasPressedThisFrame() ? CharacterEmote.Victory : CharacterEmote.None;
        command.emote = unblocked && _playerActions.EmoteDefeat.WasPressedThisFrame() ? CharacterEmote.Defeat : command.emote;
    }

    public void ClearInput(ref UserCommand command)     
    {
        maxMoveMagnitude = 0;
        command.ClearCommand();
    }
}
