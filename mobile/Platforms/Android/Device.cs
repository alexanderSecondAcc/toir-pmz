using Android.App;
using Android.Content;
using Android.Hardware.Biometrics;
using Android.OS;
using Java.Lang;

namespace Toir.Mobile;

public static partial class Device
{
    private const string Channel = "toir";
    private static int _nextId;

    public static partial Task<bool> CheckBiometricAsync()
    {
        var result = new TaskCompletionSource<bool>();
        var activity = Platform.CurrentActivity!;
        using var builder = new BiometricPrompt.Builder(activity);
        builder.SetTitle("Вход в ТОиР")
            .SetNegativeButton("Войти по паролю", activity.MainExecutor!, new Cancel(result))
            .Build()
            .Authenticate(new CancellationSignal(), activity.MainExecutor!, new Callback(result));
        return result.Task;
    }

    public static partial void Notify(string title, string text)
    {
        var context = Android.App.Application.Context;
        var manager = (NotificationManager)context.GetSystemService(Context.NotificationService)!;
        manager.CreateNotificationChannel(new NotificationChannel(Channel, "Заявки и ТО", NotificationImportance.High));
        var open = PendingIntent.GetActivity(context, 0, new Intent(context, typeof(MainActivity)), PendingIntentFlags.Immutable);
        manager.Notify(Interlocked.Increment(ref _nextId), new Notification.Builder(context, Channel)
            .SetContentTitle(title)!.SetContentText(text)!.SetAutoCancel(true)!.SetContentIntent(open)!
            .SetSmallIcon(Android.Resource.Drawable.IcDialogInfo)!.Build());
    }

    public static partial Task RequestNotificationsAsync() => Permissions.RequestAsync<Permissions.PostNotifications>();

    private class Callback(TaskCompletionSource<bool> result) : BiometricPrompt.AuthenticationCallback
    {
        public override void OnAuthenticationSucceeded(BiometricPrompt.AuthenticationResult? r) => result.TrySetResult(true);
        public override void OnAuthenticationError(BiometricErrorCode code, ICharSequence? message) => result.TrySetResult(false);
    }

    private class Cancel(TaskCompletionSource<bool> result) : Java.Lang.Object, IDialogInterfaceOnClickListener
    {
        public void OnClick(IDialogInterface? dialog, int which) => result.TrySetResult(false);
    }
}
