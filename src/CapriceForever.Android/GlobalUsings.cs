// The windows of the application are, on Android, views shown in tabs of the main view (Mobile/MobileWindow.cs),
// and the sound goes out through AudioTrack (AndroidAudioOutput.cs) instead of OpenAL.
global using Window = CapriceForever.Desktop.Mobile.MobileWindow;
global using OpenALAudioOutput = CapriceForever.Desktop.Audio.AndroidAudioOutput;
