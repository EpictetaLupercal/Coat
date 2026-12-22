// Coat — Epicteta Lupercal
using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace Coat;

public static class App
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.FirstOrDefault() == "--bench-project-3d")
            return MainWindow.RunProject3DBenchmark(args.Skip(1).ToArray());
        if (args.FirstOrDefault() is "--test-project-gpu" or "--test-project-axes")
            return MainWindow.VerifyGpuProjectView(args.ElementAtOrDefault(1) ?? "gpu-checks", args[0] == "--test-project-axes");
        if (args.FirstOrDefault() is "--test-unreal-sync" or "--test-unreal-editor" or "--test-unreal-textures")
            return MainWindow.VerifyUnrealSync(args.ElementAtOrDefault(1) ?? "unreal-checks", args[0] != "--test-unreal-sync", args[0] == "--test-unreal-textures");
        if (args.FirstOrDefault() == "--test-map-import")
        {
            try { MapImportTests.Run(args.ElementAtOrDefault(1) ?? "map-import-checks", args.Skip(2)); return 0; }
            catch (Exception ex) { File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "test-error.txt"), ex.ToString()); return 1; }
        }
        bool objExportTest = args.FirstOrDefault() == "--test-obj-export";
        bool modelImportTest = args.FirstOrDefault() == "--test-model-import";
        bool faceLightingTest = args.FirstOrDefault() == "--test-face-lighting";
        bool cameraProjectionTest = args.FirstOrDefault() == "--test-camera-projections";
        bool outlineTest = args.FirstOrDefault() == "--test-selection-outline";
        bool brushTest=args.FirstOrDefault()=="--test-brush-editor";
        bool clipShortcutTest=args.FirstOrDefault()=="--test-clip-shortcut";
        bool viewportAppearanceTest=args.FirstOrDefault()=="--test-viewport-appearance";
        bool textureCameraTest = args.FirstOrDefault() == "--test-texture-camera";
        bool archTest = args.FirstOrDefault() == "--test-arch";
        bool viewportGesturesTest = args.FirstOrDefault() == "--test-viewport-gestures";
        bool materialTest = args.FirstOrDefault() == "--test-material-editing";
        bool differenceTest = args.FirstOrDefault() == "--test-inspector-difference";
        bool boxAnchorsTest=args.FirstOrDefault()=="--test-box-anchors";
        bool brushPreviewTest=args.FirstOrDefault()=="--test-brush-preview";
        bool preferencesTest=args.FirstOrDefault()=="--test-editor-preferences";
        bool projectViewTest = args.FirstOrDefault() == "--test-project-view";
        bool view3DTest = args.Length > 0 && args[0] == "--test-3d-view";
        bool editorSoundsTest = args.Length > 0 && args[0] == "--test-editor-sounds";
        bool geometryToolsTest = args.Length > 0 && args[0] == "--test-geometry-tools";
        bool selectionFocusTest = args.Length > 0 && args[0] == "--test-selection-focus";
        bool editorLayoutTest = args.Length > 0 && args[0] == "--test-editor-layout";
        bool contextOptionsTest = args.Length > 0 && args[0] == "--test-context-options";
        bool feedbackTest = args.Length > 0 && args[0] == "--test-interaction-feedback";
        bool rtsTest = args.Length > 0 && args[0] == "--test-rts";
        bool presentationTest = args.Length > 0 && args[0] is "--test-presented-fps" or "--test-presented-fps-unavailable";
        if (objExportTest || modelImportTest || faceLightingTest || cameraProjectionTest || outlineTest || textureCameraTest || archTest || viewportGesturesTest || materialTest || differenceTest || boxAnchorsTest || viewportAppearanceTest || clipShortcutTest || preferencesTest || brushPreviewTest || brushTest || projectViewTest || view3DTest || editorSoundsTest || geometryToolsTest || selectionFocusTest || editorLayoutTest || contextOptionsTest || feedbackTest || rtsTest || presentationTest || args.Contains("--self-test"))
        {
            try
            {
                string output = args.Length > 1 ? args[1] : Path.Combine(AppContext.BaseDirectory, "test-output");
                if (objExportTest) MainWindow.VerifyObjExport(output);
                else if (modelImportTest) MainWindow.VerifyModelImport(output);
                else if (faceLightingTest) MainWindow.VerifyFaceLighting(output);
                else if (cameraProjectionTest) MainWindow.VerifyCameraProjections(output);
                else if (outlineTest) MainWindow.VerifySelectionOutline(output);
                else if (textureCameraTest) MainWindow.VerifyTextureAndCamera(output);
                else if (archTest) MainWindow.VerifyArches(output);
                else if (viewportGesturesTest) MainWindow.VerifyViewportGestures(output);
                else if (materialTest) MainWindow.VerifyMaterialEditing(output);
                else if (differenceTest) MainWindow.VerifyInspectorDifference(output);
                else if (boxAnchorsTest) MainWindow.VerifyBoxAnchors(output);
                else if (viewportAppearanceTest) MainWindow.VerifyViewportAppearance(output);
                else if (clipShortcutTest) MainWindow.VerifyClipShortcut(output);
                else if (preferencesTest) MainWindow.VerifyEditorPreferences(output);
                else if (brushPreviewTest) MainWindow.VerifyBrushPreview(output);
                else if (brushTest) MainWindow.VerifyBrushEditor(output);
                else if (projectViewTest) MainWindow.VerifyProjectView(output);
                else if (presentationTest) PresentedFpsTests.Run(output, args[0] == "--test-presented-fps-unavailable");
                else if (view3DTest) View3DTests.Run(output);
                else if (editorSoundsTest) EditorSoundTests.Run(output);
                else if (geometryToolsTest) GeometryToolTests.Run(output);
                else if (selectionFocusTest) SelectionFocusTests.Run(output);
                else if (editorLayoutTest) EditorLayoutTests.Run(output);
                else if (contextOptionsTest) ContextOptionsTests.Run(output);
                else if (feedbackTest) InteractionFeedbackTests.Run(output);
                else if (rtsTest) RtsTests.Run(output);
                else SelfTests.Run(output);
                return 0;
            }
            catch (Exception ex) { File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "test-error.txt"), ex.ToString()); return 1; }
        }
        var app = new Application();
        app.DispatcherUnhandledException += (_, e) =>
        {
            AppDialog.Show(L.T("Coat a rencontré un problème :\n\n") + e.Exception.Message + L.T("\n\nEnregistrez votre plan dans un nouveau fichier si possible."), "Coat", MessageBoxButton.OK, MessageBoxImage.Error); e.Handled = true;
        };
        var window = new MainWindow(); window.LoadPreferences(); window.LoadPalette();
        window.ShowInitialView();
        if (args.Length > 0 && File.Exists(args[0])) window.Loaded += (_, _) => window.OpenPath(Path.GetFullPath(args[0]));
        return app.Run(window);
    }
}
