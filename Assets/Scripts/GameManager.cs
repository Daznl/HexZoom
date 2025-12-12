using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class GameManager : MonoBehaviour
{
    // 🔹 References to ScriptableObjects for each hexagon level
    //public Level1HexagonType level1Types;
    //public Level2HexagonType level2Types;
    //public Level3HexagonType level3Types;
    //public Level4HexagonType level4Types;

    public enum GameState
    {
        WaitingForInput,
        GridLevel1,
        GridLevel2,
        GridLevel3,
        GridLevel4   // 🔹 Added new state for Level 4
    }

    public GameState currentState = GameState.WaitingForInput;

    public MapRebuilder mapRebuilder;

    public HexTypeAssigner hexTypeAssigner;

    private void OnDisable()
    {
        inputManager.OnGenerateButtonPressed -= mapRebuilder.HandleGenerateRequest;
    }

    public List<Level1Hexagon> level1Hexagons = new List<Level1Hexagon>();
    public List<Level2Hexagon> level2Hexagons = new List<Level2Hexagon>();
    public List<Level3Hexagon> level3Hexagons = new List<Level3Hexagon>();
    public List<Level4Hexagon> level4Hexagons = new List<Level4Hexagon>();

    public Dictionary<(int ring, int posIndex), Level1Hexagon> level1HexLookup
    = new Dictionary<(int ring, int posIndex), Level1Hexagon>();

    public Dictionary<(int ring, int l1, int l2), Level2Hexagon> level2HexLookup
    = new Dictionary<(int, int, int), Level2Hexagon>();

    public Dictionary<(int ring, int l1, int l2, int l3), Level3Hexagon> level3HexLookup
    = new Dictionary<(int, int, int, int), Level3Hexagon>();

    public Dictionary<(int ring, int l1, int l2, int l3, int l4), Level4Hexagon> level4HexLookup
    = new Dictionary<(int, int, int, int, int), Level4Hexagon>();

    public GameManagerStateFunctions gMStateFunction;
    public InputManager inputManager;
    public CreateHexagonMap createHexagonMap;


    private int currentRadius;
    private Camera mainCamera;
    private float originalCameraSize;
    private Quaternion originalCameraRotation;

    private float zoomMultiplier = 1.25f;
    private float rotationAngle = 19.11f;
    private void Start()
    {
        //inputManager.OnGenerateButtonPressed += HandleGridGeneration;
        inputManager.OnGenerateButtonPressed += mapRebuilder.HandleGenerateRequest;
        mainCamera = Camera.main;

        originalCameraSize = mainCamera.orthographicSize;
        originalCameraRotation = mainCamera.transform.rotation;

        // Initialize the GameManager reference in GameManagerStateFunctions
        gMStateFunction.Initialize(this, mainCamera, originalCameraRotation, originalCameraSize, zoomMultiplier, rotationAngle);
    }

    private void Update()
    {
        switch (currentState)
        {
            case GameState.GridLevel4:
                if (Input.GetKeyDown(KeyCode.Q))
                {
                    gMStateFunction.DisableHexagons(level4Hexagons);
                    gMStateFunction.ReturnToGridLevel3();
                }
                break;

            case GameState.GridLevel3:
                if (Input.GetKeyDown(KeyCode.Q))
                {
                    gMStateFunction.DisableHexagons(level3Hexagons);
                    gMStateFunction.ReturnToGridLevel2();
                }
                else if (Input.GetKeyDown(KeyCode.E))
                {
                    gMStateFunction.EnableHexagons(level4Hexagons);
                    gMStateFunction.EnterGridLevel(GameState.GridLevel4);
                }
                break;

            case GameState.GridLevel2:
                if (Input.GetKeyDown(KeyCode.Q))
                {
                    gMStateFunction.DisableHexagons(level2Hexagons);
                    gMStateFunction.ReturnToGridLevel1();
                }
                else if (Input.GetKeyDown(KeyCode.E))
                {
                    gMStateFunction.EnableHexagons(level3Hexagons);
                    gMStateFunction.EnterGridLevel(GameState.GridLevel3);
                }
                break;

            case GameState.GridLevel1:
                if (Input.GetKeyDown(KeyCode.E))
                {
                    gMStateFunction.EnableHexagons(level2Hexagons);
                    gMStateFunction.EnterGridLevel(GameState.GridLevel2);
                }
                break;
        }

        if (currentState != GameState.WaitingForInput)
        {
            inputManager.HandleCameraMovement();
        }
    }

    public Level1Hexagon FindHex(int ring, int posIndex)
    {
        level1HexLookup.TryGetValue((ring, posIndex), out var hex);
        return hex;
    }

    private void HandleGridGeneration(int radius)
    {
        if (currentState == GameState.WaitingForInput)
        {
            Debug.Log("Generating hexagon map with radius: " + radius);
            currentRadius = radius;

            createHexagonMap.GenerateHexagonMap(radius);

            currentState = GameState.GridLevel1;
        }
    }

    public void ResetGame()
    {
        DestroyHexagons(level1Hexagons);
        DestroyHexagons(level2Hexagons);
        DestroyHexagons(level3Hexagons);
        DestroyHexagons(level4Hexagons); // 🔹 Clear Level 4 too

        level1Hexagons.Clear();
        level2Hexagons.Clear();
        level3Hexagons.Clear();
        level4Hexagons.Clear();

        level1HexLookup.Clear();

        currentState = GameState.WaitingForInput;
        Debug.Log("Game has been reset.");
    }

    private void DestroyHexagons<T>(List<T> hexagonList) where T : MonoBehaviour
    {
        foreach (T hex in hexagonList)
        {
            Destroy(hex.gameObject);
        }
    }
    
    
}