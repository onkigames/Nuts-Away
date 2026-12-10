using TMPro;
using UnityEngine;

public class GameplayPanel : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI levelText;
    void Start()
    {
        if (levelText != null) levelText.text = "Level "+Data.Level;
    }

    // Update is called once per frame
    void Update()
    {
        
    }
}
