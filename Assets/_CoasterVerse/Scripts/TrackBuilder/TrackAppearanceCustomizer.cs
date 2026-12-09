using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(TrackBuilderManager))]
public class TrackAppearanceCustomizer : MonoBehaviour
{
  [System.Serializable]
  public struct TrackTheme
  {
    public string themeName;
    public Color railColor;
    public Color bedColor;
    public Color supportColor;
  }

  [Header("Preset Color Themes")]
  public List<TrackTheme> themes = new List<TrackTheme>
  {
    new TrackTheme { themeName = "Classic Steel", railColor = new Color(0.85f, 0.2f, 0.2f), bedColor = new Color(0.25f, 0.28f, 0.32f), supportColor = new Color(0.65f, 0.68f, 0.72f) },
    new TrackTheme { themeName = "Neon Cyber", railColor = new Color(0.1f, 0.9f, 1f), bedColor = new Color(0.12f, 0.14f, 0.22f), supportColor = new Color(0.45f, 0.25f, 0.85f) },
    new TrackTheme { themeName = "Gold Rush", railColor = new Color(1f, 0.78f, 0.15f), bedColor = new Color(0.35f, 0.22f, 0.14f), supportColor = new Color(0.55f, 0.45f, 0.35f) }
  };

  private TrackBuilderManager builder;
  private TrackSupportGenerator supportGenerator;
  private int currentThemeIndex = 0;

  private Material railMat;
  private Material bedMat;
  private Material supportMat;

  private void Awake()
  {
    builder = GetComponent<TrackBuilderManager>();
    supportGenerator = GetComponent<TrackSupportGenerator>();
    CreateMaterials();
  }

  private void Start()
  {
    if (themes.Count > 0)
    {
      ApplyTheme(0);
    }
  }

  private void CreateMaterials()
  {
    Shader shader = Shader.Find("Universal Render Pipeline/Lit");
    if (shader == null) shader = Shader.Find("Standard");

    railMat = new Material(shader);
    bedMat = new Material(shader);
    supportMat = new Material(shader);
  }

  public void CycleNextTheme()
  {
    if (themes.Count == 0) return;
    currentThemeIndex = (currentThemeIndex + 1) % themes.Count;
    ApplyTheme(currentThemeIndex);
  }

  public void ApplyTheme(int index)
  {
    if (index < 0 || index >= themes.Count) return;
    currentThemeIndex = index;
    SetCustomColors(themes[index].railColor, themes[index].bedColor, themes[index].supportColor);
  }

  public void SetCustomColors(Color railColor, Color bedColor, Color supportColor)
  {
    if (railMat == null) CreateMaterials();

    railMat.color = railColor;
    bedMat.color = bedColor;
    supportMat.color = supportColor;

    if (supportGenerator != null)
    {
      supportGenerator.pillarMaterial = supportMat;
      supportGenerator.RebuildAllSupports();
    }

    if (builder != null)
    {
      foreach (TrackPiece piece in builder.placedPieces)
      {
        ApplyMaterialsToPiece(piece);
      }
    }
  }

  public void ApplyMaterialsToPiece(TrackPiece piece)
  {
    if (piece == null || railMat == null) return;

    foreach (Renderer rend in piece.GetComponentsInChildren<Renderer>(true))
    {
      if (rend.name.Contains("Rail"))
      {
        rend.sharedMaterial = railMat;
      }
      else if (rend.name.Contains("Bed"))
      {
        rend.sharedMaterial = bedMat;
      }
    }
  }
}