using UnityEngine;
using UnityEngine.UI;
using System.Collections;
using System.Collections.Generic;
using TMPro;  // Assuming you are using TextMeshPro for the text fields

public class UIManager : MonoBehaviour
{
    public GameManager gameManager;
    public enum UIState
    { NoMap, MapGenerated, MapMakingState, DrawingLandType, DrawingResourceType, DrawingBuildingType, SaveMap, LoadMap }
    public UIState currentUIState = UIState.NoMap;
    public TMP_InputField radiusInputField;
     public TMP_InputField mapNameInputField;

    //Containers and their buttons
    public GameObject initialOptionsContainer, spawnMapButton;
    public GameObject mapOptionsContainer, drawMapButton, clearMapButton, saveMapButton;
    public GameObject drawContainer, drawLandButton, drawResourceButton, drawBuildingButton, drawBackButton;
    public GameObject resourceButtonContainer, resourceTypeButtonsContainer, cancelResourceSelectionButton, resourceBackButton;
    public GameObject buildingButtonContainer, buildingTypeButtonsContainer, cancelBuildingSelectionButton, buildingBackButton;
    public GameObject landButtonContainer, landTypeButtonsContainer, cancelLandSelectionButton, LandBackButton;
    public GameObject saveMapContainer, saveButton, saveBackButton;
    public GameObject loadMapContainer, loadButton, loadBackButton; public TMP_Dropdown fileDropdown;
    public bool isTypeSelectionModeActive = false;
     public bool isResourceSelectionModeActive = false;
    public bool isBuildingSelectionModeActive = false;

    public string selectedLandTypeOption;

    private void Start()
    {        
        SetUIState(UIState.NoMap);
        cancelLandSelectionButton.SetActive(false); // Ensure cancel button is hidden initially
        cancelResourceSelectionButton.SetActive(false);
        cancelBuildingSelectionButton.SetActive(false);
    }

    
    public void EnterDrawingResourceTypeState() => SetUIState(UIState.DrawingResourceType);
    public void EnterDrawingBuildingTypeState() => SetUIState(UIState.DrawingBuildingType);
    public void EnterSaveMapState() => SetUIState(UIState.SaveMap); 
    public void EnterMapMakingState() => SetUIState(UIState.MapMakingState);
    public void ReturnToMapMakingStateFromDrawing() => SetUIState(UIState.MapMakingState);
    public void ReturnToMapGeneratedState() => SetUIState(UIState.MapGenerated);

    public void ReturnToNoMapState() => SetUIState(UIState.NoMap);


    // Update the UI based on the state
    public void SetUIState(UIState newState)
    {
        currentUIState = newState;
        DisableAllContainers();

        switch (currentUIState)
        {
            case UIState.NoMap:
                initialOptionsContainer.SetActive(true);
                SetContainerChildrenActive(initialOptionsContainer, true);
                break;

            case UIState.MapGenerated:
                mapOptionsContainer.SetActive(true);
                SetContainerChildrenActive(mapOptionsContainer, true);
                break;

            case UIState.MapMakingState:
                drawContainer.SetActive(true);
                SetContainerChildrenActive(drawContainer, true);
                break;

            case UIState.DrawingLandType:
                landButtonContainer.SetActive(true);
                SetContainerChildrenActive(landButtonContainer, true);
                break;

            case UIState.DrawingResourceType:
                resourceButtonContainer.SetActive(true);
                SetContainerChildrenActive(resourceButtonContainer, true);
                break;

            case UIState.DrawingBuildingType:
                buildingButtonContainer.SetActive(true);
                SetContainerChildrenActive(buildingButtonContainer, true);
                break;
            case UIState.SaveMap: // New case for SaveMap UI
                saveMapContainer.SetActive(true);
                SetContainerChildrenActive(saveMapContainer, true);
                break;
            case UIState.LoadMap:
                loadMapContainer.SetActive(true);
                SetContainerChildrenActive(loadMapContainer, true);
                break;
        }
    }

    // Method to set active status for all children in a container
    private void SetContainerChildrenActive(GameObject container, bool isActive)
    {
        foreach (Transform child in container.transform)
        {
            child.gameObject.SetActive(isActive);
        }
    }

    // Helper to disable all containers
    private void DisableAllContainers()
    {
        initialOptionsContainer.SetActive(false);
        mapOptionsContainer.SetActive(false);
        drawContainer.SetActive(false);
        resourceButtonContainer.SetActive(false);
        buildingButtonContainer.SetActive(false);
        landButtonContainer.SetActive(false);
        saveMapContainer.SetActive(false);
        loadMapContainer.SetActive(false);
    }

    private void DisableAllCancelButtons()
    {
        cancelLandSelectionButton.SetActive(false);
        cancelResourceSelectionButton.SetActive(false);
        cancelBuildingSelectionButton.SetActive(false);
    }

     public void ClearMap()
    {
        gameManager.ResetGame();  // Call GameManager to handle the reset
        SetUIState(UIState.NoMap);  // Return UI to the NoMap state
    }
}