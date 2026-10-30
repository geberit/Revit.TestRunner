using System;
using System.Reflection;
using System.Runtime.Loader;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Autodesk.Revit.UI;
using Revit.TestRunner.Addin.Server;
using Revit.TestRunner.Addin.UI;
using Revit.TestRunner.Commands;
using Revit.TestRunner.Server;

namespace Revit.TestRunner.Addin
{
    /// <summary>
    /// Entreance object for the Revit.TestRunner addin in Revit.
    /// </summary>
    public class Main : IExternalApplication
    {
        private RunnerController mController;

        public Result OnStartup( UIControlledApplication application )
        {
            try {
                Log.Info( $"Revit.TestRunner started v{Assembly.GetExecutingAssembly().GetName().Version} '{DateTime.Now}'" );
                Log.Info( $"{Environment.OSVersion}, NetFX {Environment.Version}" );
                Log.Debug( $"Log Directory '{Log.LogDirectory}'" );
                Log.Debug( $"CurrentAppDomain.ApplicationBase '{AppDomain.CurrentDomain.BaseDirectory}'" );
                Log.Info( $"Revit.TestRunner runs in ALC {Runner.TestAssemblyResolver.DescribeLoadContext( typeof( Main ).Assembly )}" );
            }
            catch {
                // logging must never prevent the startup
            }

            // The ribbon and the dialog are optional, the service must start anyway.
            mController = new RunnerController();

            try {
                StatusWindow.ViewModel = new StatusViewModel( mController, new RunHistoryReader( RunnerController.TestDirectory ), new MessageBoxDialogService() );
            }
            catch( Exception e ) {
                Log.Error( "Test Runner dialog could not be created", e );
            }

            try {
                CreateRibbon( application );
            }
            catch( Exception e ) {
                Log.Error( "Ribbon could not be created", e );
            }

            try {
                mController.Start( application );
            }
            catch( Exception e ) {
                Log.Error( "Revit.TestRunner service could not be started", e );
                return Result.Failed;
            }

            return Result.Succeeded;
        }

        public Result OnShutdown( UIControlledApplication application )
        {
            try {
                StatusWindow.Close();
            }
            catch( Exception e ) {
                Log.Error( "Test Runner dialog could not be closed", e );
            }

            try {
                mController?.Stop();
            }
            catch( Exception e ) {
                Log.Error( "Revit.TestRunner service could not be stopped", e );
            }

            return Result.Succeeded;
        }

        private static void CreateRibbon( UIControlledApplication application )
        {
            const string panelName = "TestRunner";

            RibbonPanel ribbonPanel = application.GetRibbonPanels( Tab.AddIns ).FirstOrDefault( p => p.Name == panelName )
                                      ?? application.CreateRibbonPanel( panelName );

            string command = typeof( OpenCommand ).FullName;

            PushButtonData buttonData = new PushButtonData( command, "Open Panel", Assembly.GetExecutingAssembly().Location, command ) {
                ToolTip = "Open the Test Runner dialog.\nService status, recent test runs and the standalone Test Runner app.",
                Image = GetImage( "Testing.png", 16 ),
                LargeImage = GetImage( "Testing.png", 32 ),
                AvailabilityClassName = typeof( AvailableAlways ).FullName
            };

            ribbonPanel.AddItem( buttonData );
        }

        private static ImageSource GetImage( string name, int size )
        {
            try {
                // Resolve the pack URI assembly in the TestRunner ALC (isolated add-in context).
                using var scope = AssemblyLoadContext.EnterContextualReflection( typeof( Main ).Assembly );
                string assemblyName = Assembly.GetExecutingAssembly().GetName().Name;
                var uri = new Uri( $"pack://application:,,,/{assemblyName};component/Commands/Pic/{name}", UriKind.Absolute );

                var image = new BitmapImage();
                image.BeginInit();
                image.UriSource = uri;
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.EndInit();

                return Thumbnail( image, size );
            }
            catch( Exception e ) {
                Log.Warn( $"Ribbon image '{name}' could not be loaded: {e.Message}" );
                return null;
            }
        }

        private static ImageSource Thumbnail( ImageSource source, int size )
        {
            Rect rect = new Rect( 0, 0, size, size );
            DrawingVisual drawingVisual = new DrawingVisual();
            using( DrawingContext drawingContext = drawingVisual.RenderOpen() ) {
                drawingContext.DrawImage( source, rect );
            }

            RenderTargetBitmap resizedImage = new RenderTargetBitmap( (int)rect.Width, (int)rect.Height, 96, 96, PixelFormats.Default );
            resizedImage.Render( drawingVisual );
            resizedImage.Freeze();

            return resizedImage;
        }
    }
}
