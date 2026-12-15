# Grass interaction test scenes

Open the folder matching the implementation you want to inspect:

| Folder | Scene purpose |
| --- | --- |
| `01_Legacy_Debug` | Original terrain-detail debug scene and single-blade baseline |
| `02_Independent_Variants/01_RenderTexture_GPU` | GPU RenderTexture interaction field |
| `02_Independent_Variants/02_ComputeField_GPU` | Compute Shader interaction field |
| `02_Independent_Variants/03_StructuredBuffer_GPU` | StructuredBuffer contact zones |
| `02_Independent_Variants/04_CpuGrid_Burst` | CPU Jobs/Burst spatial grid |
| `02_Independent_Variants/05_PerBladePhysics_Comparison` | Per-blade physics comparison |

The `00_Support` folder contains only shared debug material and terrain data, not test scenes.
