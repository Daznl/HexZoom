using System.Collections;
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

    public void Initialize(GameManager gm, Camera camera, Quaternion cameraRotation, float cameraSize, float zoom, float angle)
    {
        gameManager = gm;
        mainCamera = camera;
        originalCameraRotation = cameraRotation;
        originalCameraSize = cameraSize;
        zoomMultiplier = zoom;
        rotationAngle = angle;
    }

    private void SetHexagonsVisible<T>(List<T> hexagonList, bool isActive) where T : MonoBehaviour
    {
        foreach (T hex in hexagonList)
        {
            Renderer renderer = hex.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.enabled = isActive;
            }

            Collider2D[] colliders = hex.GetComponents<Collider2D>();
            foreach (Collider2D collider in colliders)
            {
                collider.enabled = isActive;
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

    public void EnterGridLevel(GameManager.GameState targetState)
    {
        Debug.Log($"Entering {targetState}...");
        gameManager.currentState = targetState;
        mainCamera.transform.Rotate(Vector3.forward, rotationAngle);
        mainCamera.orthographicSize *= zoomMultiplier;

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

    public void EnterInitialGridLevel1State()
    {
        mainCamera.transform.rotation = originalCameraRotation;
        mainCamera.orthographicSize = originalCameraSize;

        EnableHexagons(gameManager.level1Hexagons);
        DisableHexagons(gameManager.level2Hexagons);
        DisableHexagons(gameManager.level3Hexagons);
        DisableHexagons(gameManager.level4Hexagons);

        gameManager.currentState = GameManager.GameState.GridLevel1;
        Debug.Log("Map loaded: Entering initial GridLevel1 state.");
    }

    public void ReturnToGridLevel1()
    {
        ReturnToState(GameManager.GameState.GridLevel1, originalCameraRotation, originalCameraSize);
    }

    public void ReturnToGridLevel2()
    {
        ReturnToState(
            GameManager.GameState.GridLevel2,
            mainCamera.transform.rotation * Quaternion.Euler(0, 0, -rotationAngle),
            mainCamera.orthographicSize / zoomMultiplier
        );
    }

    public void ReturnToGridLevel3()
    {
        ReturnToState(
            GameManager.GameState.GridLevel3,
            mainCamera.transform.rotation * Quaternion.Euler(0, 0, -rotationAngle),
            mainCamera.orthographicSize / zoomMultiplier
        );
    }

    private void ReturnToState(GameManager.GameState targetState, Quaternion cameraRotation, float cameraZoom)
    {
        Debug.Log($"Returning to {targetState}...");
        mainCamera.transform.rotation = cameraRotation;
        mainCamera.orthographicSize = cameraZoom;
        gameManager.currentState = targetState;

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
        }
    }
}