
using UnityEngine;
using TMPro; // Import TMP namespace
using UnityEngine.UI;

public class InputManager : MonoBehaviour
{
    public TMP_InputField radiusInputField; // Change to TMP_InputField
    public Button generateButton; // The button itself doesn't need to be TMP, so it's kept as Button.

    public UIManager uiManager;  // Reference to the UIManager script
    public delegate void GenerateButtonPressed(int radius);
    public event GenerateButtonPressed OnGenerateButtonPressed;

    public delegate void CameraControlTriggered();
    public event CameraControlTriggered OnCameraControlTriggered;

    private void Start()
    {
        generateButton.onClick.AddListener(OnGenerateButtonClick);
    }

    void OnGenerateButtonClick()
    {
        string inputText = radiusInputField.text; // Use TMP text
        if (int.TryParse(inputText, out int radius))
        {
            Debug.Log("Input received: " + radius);
            OnGenerateButtonPressed?.Invoke(radius);

            // Call the UIManager to switch to the MapGenerated UI state
            uiManager.SetUIState(UIManager.UIState.MapGenerated);
        }
        else
        {
            Debug.Log("Invalid input, please enter a number.");
        }
    }

    public void HandleCameraMovement()
    {
        float moveSpeed = 5f;
        float zoomSpeed = 10f;

        if (Input.GetKey(KeyCode.W))
        {
            Camera.main.transform.position += Vector3.up * moveSpeed * Time.deltaTime;
        }
        if (Input.GetKey(KeyCode.S))
        {
            Camera.main.transform.position += Vector3.down * moveSpeed * Time.deltaTime;
        }
        if (Input.GetKey(KeyCode.A))
        {
            Camera.main.transform.position += Vector3.left * moveSpeed * Time.deltaTime;
        }
        if (Input.GetKey(KeyCode.D))
        {
            Camera.main.transform.position += Vector3.right * moveSpeed * Time.deltaTime;
        }

        float scroll = Input.GetAxis("Mouse ScrollWheel");
        Camera.main.orthographicSize -= scroll * zoomSpeed;
        Camera.main.orthographicSize = Mathf.Clamp(Camera.main.orthographicSize, 5f, 50f);
    }

    private void Update()
    {
        if (OnCameraControlTriggered != null)
        {
            OnCameraControlTriggered.Invoke();
        }
    }
}