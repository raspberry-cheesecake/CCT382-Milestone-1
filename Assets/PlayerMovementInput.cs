using UnityEngine;
using UnityEngine.InputSystem;
using Unity.Cinemachine;

/// <summary>
/// LAB 3 - GOAL 2 & GOAL 3
///
/// You don't need to know C# to finish this script. Read the plain-language
/// comments above each section, then fill in the ONE blank near the bottom
/// marked "TODO" - that's the only line you need to write yourself.
///
/// What this script does, in order, every time the game runs:
///   1. Find the "Move" action inside PlayerControls.inputactions.
///   2. Turn that action on so it starts listening for WASD / left stick.
///   3. Every single frame, ask it "what's the current input?" and store
///      the answer.
///   4. Hand that answer to the Animator so your 2D Freeform Directional
///      blend tree (Goal 3) knows which way to blend.
///
/// Setup reminder: this script goes on your character, alongside its
/// Animator component, and you drag PlayerControls.inputactions into the
/// "Input Actions" slot in the Inspector.
/// </summary>
[RequireComponent(typeof(Animator))]
[RequireComponent(typeof(CharacterController))]
public class PlayerMovementInput : MonoBehaviour
{
    [Header("Input")]
    [Tooltip("Drag PlayerControls.inputactions here.")]
    [SerializeField] private InputActionAsset inputActions;
    [SerializeField] private string actionMapName = "Player";
    [SerializeField] private string moveActionName = "Move";
    [SerializeField] private string sprintActionName = "Sprint";
    [SerializeField] private string jumpActionName = "Jump";
    [SerializeField] private string crouchActionName = "Crouch";

    [Header("Animator Parameters")]
    // These two names must exactly match the float parameters you created
    // inside the Animator (Goal 3). Capitalization matters in C# - "movex"
    // and "MoveX" are treated as two different names.
    // [SerializeField] private string moveXParam = "MoveX";
    // [SerializeField] private string moveYParam = "MoveY";
    [SerializeField] private string speedParam = "Speed";
    [SerializeField] private string jumpingParam = "IsJumping";
    // [SerializeField] private string sprintingParam = "IsSprinting";
    [SerializeField] private string crouchingParam = "IsCrouching";

    [Header("Smoothing")]
    // This one number IS a response curve, in the sense from this week's
    // reading. A small number = fast Attack = tight, snappy blending.
    // A bigger number = slow Attack = floatier, smoother blending.
    // Try changing this value and see how differently the blend feels.
    [SerializeField] private float dampTime = 0.1f;

    [Header("Movement")]
    // We are now handling movement with a CharacterController rather than with
    // rigidbody motion.
    [SerializeField] private float moveSpeed = 2f;
    [SerializeField] private float sprintSpeed = 5f;
    [SerializeField] private float crouchSpeed = 1.5f;
    [SerializeField] private float jumpHeight = 1.5f;
    [SerializeField] private float rotationSpeed = 10f;
    [SerializeField] private float gravity = -9.81f;

    [Header("Crouch Capsule")]
    // For resizing the Capsule Collider when the character is crouched
    [SerializeField] private float crouchHeight = 1f;
    [SerializeField] private float crouchTransitionSpeed = 10f;
    private float standingHeight;
    private Vector3 standingCenter;

    [Header("Camera Effects")]
    [SerializeField] private float landingShakeStrength = 0.3f;
    private CinemachineImpulseSource impulseSource;
    private bool wasGrounded;
    private bool jumpStarted = false;

    private InputAction moveAction;
    private InputAction sprintAction;
    private InputAction jumpAction;
    private InputAction crouchAction;
    private Animator animator;
    private CharacterController characterController;
    private float verticalVelocity;

    /// <summary>
    /// The current input direction, updated every frame. You won't need to
    /// touch this yourself today, but this is what a future movement script
    /// would read to actually move the character (not just animate it).
    /// </summary>
    public Vector2 MoveInput { get; private set; }

    // ------------------------------------------------------------------
    // Awake() runs ONCE, right when the game starts - before anything else.
    // This block looks inside the Input Actions asset you dragged in, finds
    // the "Player" map, and finds the "Move" action inside it. Think of it
    // as Unity double-checking everything is wired up correctly and giving
    // you a clear error message in the Console if it isn't.
    // You don't need to write anything in this block.
    // ------------------------------------------------------------------
    private void Awake()
    {
        animator = GetComponent<Animator>();
        characterController = GetComponent<CharacterController>();
        impulseSource = GetComponent<CinemachineImpulseSource>();

        wasGrounded = characterController.isGrounded;

        standingHeight = characterController.height;
        standingCenter = characterController.center;

        if (inputActions == null)
        {
            Debug.LogError($"{name}: No InputActionAsset assigned to PlayerMovementInput. " +
                            "Drag PlayerControls.inputactions into the Input Actions field.");
            return;
        }

        var map = inputActions.FindActionMap(actionMapName, throwIfNotFound: false);
        if (map == null)
        {
            Debug.LogError($"{name}: Action map \"{actionMapName}\" not found in {inputActions.name}.");
            return;
        }

        moveAction = map.FindAction(moveActionName, throwIfNotFound: false);
        if (moveAction == null)
        {
            Debug.LogError($"{name}: Action \"{moveActionName}\" not found in map \"{actionMapName}\".");
        }

        sprintAction = map.FindAction(sprintActionName, throwIfNotFound: false);
        if (sprintAction == null)
        {
            Debug.LogError($"{name}: Action \"{sprintActionName}\" not found in map \"{actionMapName}\".");
        }

        jumpAction = map.FindAction(jumpActionName, throwIfNotFound: false);
        if (jumpAction == null)
        {
            Debug.LogError($"{name}: Action \"{jumpActionName}\" not found in map \"{actionMapName}\".");
        }

        crouchAction = map.FindAction(crouchActionName, throwIfNotFound: false);
        if (crouchAction == null)
        {
            Debug.LogError($"{name}: Action \"{crouchActionName}\" not found in map \"{actionMapName}\".");
        }
    }

    // ------------------------------------------------------------------
    // OnEnable / OnDisable turn the action's "listening" on and off,
    // matching whether this GameObject is active in the scene.
    //
    // This is the single most common thing people forget when using the
    // Input System - if you skip this, moveAction never wakes up and
    // your input will silently do nothing. It's the #1 pitfall from the
    // deck ("Actions never fire") for a reason.
    // You don't need to write anything in this block.
    // ------------------------------------------------------------------
    private void OnEnable()
    {
        moveAction?.Enable();
        sprintAction?.Enable();
        jumpAction?.Enable();
        crouchAction?.Enable();
    }

    private void OnDisable()
    {
        moveAction?.Disable();
        sprintAction?.Disable();
        jumpAction?.Disable();
        crouchAction?.Disable();
    }

    // Resize Capsule Collider when crouched
    private void UpdateCrouchCapsule(bool isCrouching)
    {
        float targetHeight = isCrouching ? crouchHeight : standingHeight;

        float newHeight = Mathf.MoveTowards(characterController.height, targetHeight, crouchTransitionSpeed * Time.deltaTime
        );

        // Keep the bottom of the capsule at the same height
        float bottom = standingCenter.y - standingHeight / 2f;

        Vector3 targetCenter = standingCenter;
        targetCenter.y = bottom + newHeight / 2f;

        characterController.height = newHeight;
        characterController.center = targetCenter;
    }

    // ------------------------------------------------------------------
    // Update() runs once per frame - potentially dozens or hundreds of
    // times per second. This is where the "click" from the reading
    // actually gets read and turned into something the game can use.
    // ------------------------------------------------------------------
    private void Update()
    {
        // Ask the Move action: "what's the current WASD / left-stick value
        // right now?" It comes back as a Vector2: x is left/right, y is
        // up/down. (0,0) means no input at all.
        MoveInput = moveAction != null ? moveAction.ReadValue<Vector2>() : Vector2.zero;

        bool isCrouching = crouchAction != null && crouchAction.IsPressed() && characterController.isGrounded;
        UpdateCrouchCapsule(isCrouching);
        bool isSprinting = sprintAction != null && sprintAction.IsPressed() && MoveInput.sqrMagnitude > 0.01f && !isCrouching;
        Vector3 moveDirection = new Vector3(MoveInput.x, 0f, MoveInput.y);

        // Clamp direction at 1 for all directions
        moveDirection = Vector3.ClampMagnitude(moveDirection, 1f);
        
        if (moveDirection.sqrMagnitude > 0.01f)
        {
            Quaternion targetRotation =
                Quaternion.LookRotation(moveDirection);

            transform.rotation = Quaternion.Slerp(
                transform.rotation,
                targetRotation,
                rotationSpeed * Time.deltaTime
            );
        }

        float speed = isCrouching ? crouchSpeed : (isSprinting ? sprintSpeed : moveSpeed);

        if (characterController.isGrounded)
        {
            if (verticalVelocity < 0f)
            {
                verticalVelocity = -2f;
            }

            if (jumpAction != null && jumpAction.WasPressedThisFrame())
            {
                verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);

                jumpStarted = true;
            }
        }
        else
        {
            verticalVelocity += gravity * Time.deltaTime;

        }

        // Horizontal movement
        Vector3 movement = moveDirection * speed;

        // Vertical movement
        movement.y = verticalVelocity;

        characterController.Move(movement * Time.deltaTime);

        bool isGroundedNow = characterController.isGrounded;

        if (jumpStarted && !wasGrounded && isGroundedNow)
        {
            impulseSource?.GenerateImpulse(landingShakeStrength);

            // Reset so it only triggers once
            jumpStarted = false;
        }

        wasGrounded = isGroundedNow;

        // ------------------------------------------------------------
        // Update Blend Tree

        animator.SetBool(jumpingParam,!characterController.isGrounded);
        animator.SetBool(crouchingParam, isCrouching);

        float animationSpeed = 0f;

        if (MoveInput.sqrMagnitude > 0.01f)
        {
            if (isCrouching)
            {
                animationSpeed = Mathf.Clamp01(MoveInput.magnitude);
            }
            else
            {
                animationSpeed = isSprinting ? 1f : 0.5f;
            }
        }
        
        animator.SetFloat(speedParam, animationSpeed, dampTime, Time.deltaTime);




        // ------------------------------------------------------------
    }
}
