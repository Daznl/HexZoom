

using UnityEngine;
using UnityEngine.UI;
using System;
using System.Collections.Generic;

public class UIContainer : MonoBehaviour
{
    // public Button backButton;   // Reference to the "Back" button
    // public Button cancelButton; // Reference to the "Cancel" button
    // public Transform buttonParent; // Parent object to hold dynamically created buttons

    // private Action<WoodType> onTypeSelected;  // Callback to handle type selection

    // // Initialize the container with button generation and callbacks
    // public void Initialize(Action<WoodType> onTypeSelectedCallback)
    // {
    //     onTypeSelected = onTypeSelectedCallback;
    //     PopulateButtons();
    // }

    // // Dynamically create buttons for each WoodType except "Nothing"
    // private void PopulateButtons()
    // {
    //     foreach (WoodType type in Enum.GetValues(typeof(WoodType)))
    //     {
    //         if (type == WoodType.Nothing) continue; // Skip the "Nothing" type

    //         // Instantiate a button and set it as a child of buttonParent
    //         Button button = new GameObject(type.ToString()).AddComponent<Button>();
    //         button.transform.SetParent(buttonParent, false);

    //         // Set button text
    //         Text buttonText = button.gameObject.AddComponent<Text>();
    //         buttonText.text = type.ToString();
    //         buttonText.alignment = TextAnchor.MiddleCenter;

    //         // Configure button appearance here (e.g., colors, fonts, etc.)

    //         // Add the onClick listener to trigger the callback with the selected type
    //         WoodType selectedType = type;  // Capture type in a local variable
    //         button.onClick.AddListener(() => onTypeSelected?.Invoke(selectedType));
    //     }
    // }

    // // Hide or show the container based on state
    // public void SetActive(bool isActive)
    // {
    //     gameObject.SetActive(isActive);
    // }
}
