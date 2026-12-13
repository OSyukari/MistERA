# ImageClassifier.exe

Standalone version of the Unity image classifier (Tools/Image Classifier) for the Mods asset packs: the work folder tree with each
folder's state, and on the ticked folders Tag (built-in WD14 tagger), Analyze, Move to category folders, Move back to root, Rename and
Restore original names, plus the report (`<root>/_image_database.html`, the same file the Unity window writes). No ComfyUI, Python or
Unity needed.

## Build

```
dotnet publish ImageClassifier -c Release
```

Output: `Tools/ImageClassifier/ImageClassifier.exe`, one self-contained file (.NET 10, win-x64). Put the WD14 model beside it:

```
Tools/ImageClassifier/
  ImageClassifier.exe
  models/wd-eva02-large-tagger-v3.onnx
  models/wd-eva02-large-tagger-v3.csv
```

Both model files come from the ComfyUI-WD14-Tagger models folder (or Hugging Face SmilingWolf/wd-eva02-large-tagger-v3:
`model.onnx` and `selected_tags.csv`, renamed). Another model folder or model can be chosen under Settings in the app.

## Use

- Root: the `Mods` folder (default: the one above the exe). Work folders are found like the Unity window does
  (`ImageWorkFolders.Find`); a root without Assetpacks folders is walked as an Assetpacks folder itself (`FindUnder`).
- The tree ticks folders (a parent ticks its children); each row shows the image count and the state (not tagged / analyzed /
  out of date), the OK (verified) toggle, and Update (analyze) / Retag (tag again + analyze) for that row.
- Move, Move back to root, Rename and Restore names show a preview first; nothing changes until Confirm.
  Move back to root puts the images a Move pass put into category folders (per `_image_moves.jsonl`) back into the work folder, keeping
  their names; images moved by hand stay. The earlier Move / Rename passes then count as undone, so the next Move is a first pass.
- Command line: `ImageClassifier.exe --root "<Mods>" [--folder "<Mods-relative path>"]` ticks only that folder and the folders under it.
  One window: a second launch hands its arguments to the running one. The Unity window's "Open in Image Classifier" and per-row Exe
  buttons use this.
- The report page saves (selection, overrides, verified folders) through the app instead of a folder picker.

## Layout

- `Program.cs`: command line and the single instance (named mutex + pipe).
- `MainWindow.cs`: the window, a single WebView2. `ui/app.html` (embedded) is the tree, the buttons and the preview; the report loads
  in a frame from the root through a virtual host, so its relative image links work. Image links open the file in the system viewer.
- `Workspace.cs`: the folders and the steps, the counterpart of the Unity window's Mods section.
- `WdTagger.cs`: `IImageTagger` running the model in-process with ONNX Runtime on DirectML (any DX12 GPU), CPU when DirectML fails.
  The port of `Tools/comfy/mistera_wd14_scored/scored_tagger.py`. `PilResample.cs`: Pillow's Lanczos resize, so preprocessing is
  byte-identical to the Python tagger.
- `Settings.cs`: inputs kept in `%LocalAppData%/MistEra/ImageClassifier/settings.json`. WebView2 data also lives there.
- Shared code is linked from `Assets/Scripts/ImageClassifier`, `Assets/Editor/ImageClassifier` and
  `Assets/Scripts/CharacterData/GlobalPortraitTemplate.cs` (see the csproj); edit it there. `GlobalPortraitTemplate.cs` compiles against
  `Tools/MistEra.ImageClassifierTests/PortraitRuntimeStubs.cs`, like the report tests. The report template is
  `Assets/Editor/ImageClassifier/DatabaseReport_Template.html`, embedded at build time.

Needs the Microsoft Edge WebView2 Runtime (included with Windows 11 and current Windows 10).

## Not in the standalone

The emotion pass (face crop + VLM, `face:` / `vlm:` scores) needs ComfyUI and stays behind the Unity window's Tag button; existing
scores are kept. The Risu card rename also stays in Unity.
