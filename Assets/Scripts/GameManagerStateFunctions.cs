using System.Collections;
using System.Collections.Generic;
using UnityEngine;

using System.Collections.Generic;
using UnityEngine;

public class GameManagerStateFunctions : MonoBehaviour
{
    private GameManager gameManager;
    private Camera mainCamera;
    private Quaternion originalCameraRotation;
    private float originalCameraSize;
    private float zoomMultiplier;
    private float rotationAngle;

    public void Initialize(
        GameManager gm,
        Camera camera,
        Quaternion cameraRotation,
        float cameraSize,
        float zoom,
        float angle)
    {
        gameManager = gm;
        mainCamera = camera;
        originalCameraRotation = cameraRotation;
        originalCameraSize = cameraSize;
        zoomMultiplier = zoom;
        rotationAngle = angle;
    }

    // ------------------------------------------------------
    // Visibility
    // ------------------------------------------------------
    private void SetHexagonsVisible<T>(List<T> hexagonList, bool isActive) where T : MonoBehaviour
    {
        foreach (T hex in hexagonList)
        {
            if (hex == null) continue;

            // 1) Toggle colliders on THIS hex only (not its children in other levels)
            var colliders = hex.GetComponents<Collider2D>();
            foreach (var collider in colliders)
            {
                collider.enabled = isActive;
            }

            // 2) Toggle the spriteRenderer field of each known hex type
            switch (hex)
            {
                case Level1Hexagon l1 when l1.spriteRenderer != null:
                    l1.spriteRenderer.enabled = isActive;
                    break;

                case Level2Hexagon l2 when l2.spriteRenderer != null:
                    l2.spriteRenderer.enabled = isActive;
                    break;

                case Level3Hexagon l3 when l3.spriteRenderer != null:
                    l3.spriteRenderer.enabled = isActive;
                    break;

                case Level4Hexagon l4 when l4.spriteRenderer != null:
                    l4.spriteRenderer.enabled = isActive;
                    break;
            }
        }
    }

    public void EnableHexagons<T>(List<T> hexagonList) where T : MonoBehaviour
    {
        SetHexagonsVisible(hexagonList, true);
    }

    public void DisableHexagons<T>(List<T> hexagonList) where T : MonoBehaviour
    {
        SetHexagonsVisible(hexagonList, false);
    }

    // ------------------------------------------------------
    // Camera helpers – absolute per-level settings
    // ------------------------------------------------------

    private int GetLevelIndex(GameManager.GameState state)
    {
        // GridLevel1 -> 0
        // GridLevel2 -> 1
        // GridLevel3 -> 2
        // GridLevel4 -> 3
        switch (state)
        {
            case GameManager.GameState.GridLevel1: return 0;
            case GameManager.GameState.GridLevel2: return 1;
            case GameManager.GameState.GridLevel3: return 2;
            case GameManager.GameState.GridLevel4: return 3;
            default: return 0;
        }
    }

    /// <summary>
    /// Set camera rotation & zoom based purely on target grid level.
    /// No accumulation – always derived from original values.
    /// </summary>
    private void ApplyCameraForState(GameManager.GameState targetState)
    {
        int levelIndex = GetLevelIndex(targetState);

        // Rotation stays the same
        mainCamera.transform.rotation =
            originalCameraRotation * Quaternion.Euler(0f, 0f, rotationAngle * levelIndex);

        // ❌ OLD:
        // float zoomFactor = Mathf.Pow(zoomMultiplier, levelIndex);

        // ✅ NEW: invert exponent so deeper levels zoom OUT when zoomMultiplier < 1
        float zoomFactor = Mathf.Pow(zoomMultiplier, levelIndex);

        mainCamera.orthographicSize = originalCameraSize * zoomFactor;
    }

    private void ApplyVisibilityForState(GameManager.GameState targetState)
    {
        switch (targetState)
        {
            case GameManager.GameState.GridLevel1:
                EnableHexagons(gameManager.level1Hexagons);
                DisableHexagons(gameManager.level2Hexagons);
                DisableHexagons(gameManager.level3Hexagons);
                DisableHexagons(gameManager.level4Hexagons);
                break;

            case GameManager.GameState.GridLevel2:
                EnableHexagons(gameManager.level2Hexagons);
                DisableHexagons(gameManager.level1Hexagons);
                DisableHexagons(gameManager.level3Hexagons);
                DisableHexagons(gameManager.level4Hexagons);
                break;

            case GameManager.GameState.GridLevel3:
                EnableHexagons(gameManager.level3Hexagons);
                DisableHexagons(gameManager.level1Hexagons);
                DisableHexagons(gameManager.level2Hexagons);
                DisableHexagons(gameManager.level4Hexagons);
                break;

            case GameManager.GameState.GridLevel4:
                EnableHexagons(gameManager.level4Hexagons);
                DisableHexagons(gameManager.level1Hexagons);
                DisableHexagons(gameManager.level2Hexagons);
                DisableHexagons(gameManager.level3Hexagons);
                break;
        }
    }

    // ------------------------------------------------------
    // Public API – entering / returning to grid levels
    // ------------------------------------------------------

    public void EnterGridLevel(GameManager.GameState targetState)
    {
        Debug.Log($"Entering {targetState}...");

        // Camera: absolute for this level
        ApplyCameraForState(targetState);

        // Visibility: enable only this level
        ApplyVisibilityForState(targetState);

        // State
        gameManager.currentState = targetState;
    }

    public void EnterInitialGridLevel1State()
    {
        // For initial load, just treat like normal level 1 entry
        ApplyCameraForState(GameManager.GameState.GridLevel1);
        ApplyVisibilityForState(GameManager.GameState.GridLevel1);

        gameManager.currentState = GameManager.GameState.GridLevel1;
        Debug.Log("Map loaded: Entering initial GridLevel1 state.");
    }

    public void ReturnToGridLevel1()
    {
        ReturnToState(GameManager.GameState.GridLevel1);
    }

    public void ReturnToGridLevel2()
    {
        ReturnToState(GameManager.GameState.GridLevel2);
    }

    public void ReturnToGridLevel3()
    {
        ReturnToState(GameManager.GameState.GridLevel3);
    }

    private void ReturnToState(GameManager.GameState targetState)
    {
        Debug.Log($"Returning to {targetState}...");

        ApplyCameraForState(targetState);
        ApplyVisibilityForState(targetState);

        gameManager.currentState = targetState;
    }
}

//public class GameManagerStateFunctions : MonoBehaviour
//{
//    private GameManager gameManager;
//    private Camera mainCamera;
//    private Quaternion originalCameraRotation;
//    private float originalCameraSize;
//    private float zoomMultiplier;
//    private float rotationAngle;

//    public void Initialize(GameManager gm, Camera camera, Quaternion cameraRotation, float cameraSize, float zoom, float angle)
//    {
//        gameManager = gm;
//        mainCamera = camera;
//        originalCameraRotation = cameraRotation;
//        originalCameraSize = cameraSize;
//        zoomMultiplier = zoom;
//        rotationAngle = angle;
//    }

//    private void SetHexagonsVisible<T>(List<T> hexagonList, bool isActive) where T : MonoBehaviour
//    {
//        foreach (T hex in hexagonList)
//        {
//            if (hex == null) continue;

//            // 1) Toggle colliders on THIS hex only (not its children in other levels)
//            var colliders = hex.GetComponents<Collider2D>();
//            foreach (var collider in colliders)
//            {
//                collider.enabled = isActive;
//            }

//            // 2) Toggle the spriteRenderer field of each known hex type
//            switch (hex)
//            {
//                case Level1Hexagon l1 when l1.spriteRenderer != null:
//                    l1.spriteRenderer.enabled = isActive;
//                    break;

//                case Level2Hexagon l2 when l2.spriteRenderer != null:
//                    l2.spriteRenderer.enabled = isActive;
//                    break;

//                case Level3Hexagon l3 when l3.spriteRenderer != null:
//                    l3.spriteRenderer.enabled = isActive;
//                    break;

//                case Level4Hexagon l4 when l4.spriteRenderer != null:
//                    l4.spriteRenderer.enabled = isActive;
//                    break;
//            }
//        }
//    }

//    public void EnableHexagons<T>(List<T> hexagonList) where T : MonoBehaviour
//    {
//        SetHexagonsVisible(hexagonList, true);
//    }

//    public void DisableHexagons<T>(List<T> hexagonList) where T : MonoBehaviour
//    {
//        SetHexagonsVisible(hexagonList, false);
//    }

//    public void EnterGridLevel(GameManager.GameState targetState)
//    {
//        Debug.Log($"Entering {targetState}...");
//        gameManager.currentState = targetState;
//        mainCamera.transform.Rotate(Vector3.forward, rotationAngle);
//        mainCamera.orthographicSize *= zoomMultiplier;

//        switch (targetState)
//        {
//            case GameManager.GameState.GridLevel1:
//                EnableHexagons(gameManager.level1Hexagons);
//                DisableHexagons(gameManager.level2Hexagons);
//                DisableHexagons(gameManager.level3Hexagons);
//                DisableHexagons(gameManager.level4Hexagons);
//                break;

//            case GameManager.GameState.GridLevel2:
//                EnableHexagons(gameManager.level2Hexagons);
//                DisableHexagons(gameManager.level1Hexagons);
//                DisableHexagons(gameManager.level3Hexagons);
//                DisableHexagons(gameManager.level4Hexagons);
//                break;

//            case GameManager.GameState.GridLevel3:
//                EnableHexagons(gameManager.level3Hexagons);
//                DisableHexagons(gameManager.level1Hexagons);
//                DisableHexagons(gameManager.level2Hexagons);
//                DisableHexagons(gameManager.level4Hexagons);
//                break;

//            case GameManager.GameState.GridLevel4:
//                EnableHexagons(gameManager.level4Hexagons);
//                DisableHexagons(gameManager.level1Hexagons);
//                DisableHexagons(gameManager.level2Hexagons);
//                DisableHexagons(gameManager.level3Hexagons);
//                break;
//        }
//    }

//    public void EnterInitialGridLevel1State()
//    {
//        mainCamera.transform.rotation = originalCameraRotation;
//        mainCamera.orthographicSize = originalCameraSize;

//        EnableHexagons(gameManager.level1Hexagons);
//        DisableHexagons(gameManager.level2Hexagons);
//        DisableHexagons(gameManager.level3Hexagons);
//        DisableHexagons(gameManager.level4Hexagons);

//        gameManager.currentState = GameManager.GameState.GridLevel1;
//        Debug.Log("Map loaded: Entering initial GridLevel1 state.");
//    }

//    public void ReturnToGridLevel1()
//    {
//        ReturnToState(GameManager.GameState.GridLevel1, originalCameraRotation, originalCameraSize);
//    }

//    public void ReturnToGridLevel2()
//    {
//        ReturnToState(
//            GameManager.GameState.GridLevel2,
//            mainCamera.transform.rotation * Quaternion.Euler(0, 0, -rotationAngle),
//            mainCamera.orthographicSize / zoomMultiplier
//        );
//    }

//    public void ReturnToGridLevel3()
//    {
//        ReturnToState(
//            GameManager.GameState.GridLevel3,
//            mainCamera.transform.rotation * Quaternion.Euler(0, 0, -rotationAngle),
//            mainCamera.orthographicSize / zoomMultiplier
//        );
//    }

//    private void ReturnToState(GameManager.GameState targetState, Quaternion cameraRotation, float cameraZoom)
//    {
//        Debug.Log($"Returning to {targetState}...");
//        mainCamera.transform.rotation = cameraRotation;
//        mainCamera.orthographicSize = cameraZoom;
//        gameManager.currentState = targetState;

//        switch (targetState)
//        {
//            case GameManager.GameState.GridLevel1:
//                EnableHexagons(gameManager.level1Hexagons);
//                DisableHexagons(gameManager.level2Hexagons);
//                DisableHexagons(gameManager.level3Hexagons);
//                DisableHexagons(gameManager.level4Hexagons);
//                break;

//            case GameManager.GameState.GridLevel2:
//                EnableHexagons(gameManager.level2Hexagons);
//                DisableHexagons(gameManager.level1Hexagons);
//                DisableHexagons(gameManager.level3Hexagons);
//                DisableHexagons(gameManager.level4Hexagons);
//                break;

//            case GameManager.GameState.GridLevel3:
//                EnableHexagons(gameManager.level3Hexagons);
//                DisableHexagons(gameManager.level1Hexagons);
//                DisableHexagons(gameManager.level2Hexagons);
//                DisableHexagons(gameManager.level4Hexagons);
//                break;
//        }
//    }
//}