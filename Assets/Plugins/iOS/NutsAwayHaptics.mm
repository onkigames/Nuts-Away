// iOS Taptic Engine feedback for NutsAwayHaptics.cs
#import <UIKit/UIKit.h>

extern "C" {

void NutsAwayHaptics_Impact(int style)
{
    dispatch_async(dispatch_get_main_queue(), ^{
        UIImpactFeedbackStyle s = UIImpactFeedbackStyleLight;
        if (style == 1) s = UIImpactFeedbackStyleMedium;
        else if (style == 2) s = UIImpactFeedbackStyleHeavy;
        else if (style == 3) s = UIImpactFeedbackStyleRigid;
        else if (style == 4) s = UIImpactFeedbackStyleSoft;
        UIImpactFeedbackGenerator *g = [[UIImpactFeedbackGenerator alloc] initWithStyle:s];
        [g prepare];
        [g impactOccurred];
    });
}

void NutsAwayHaptics_Notification(int type)
{
    dispatch_async(dispatch_get_main_queue(), ^{
        UINotificationFeedbackType t = UINotificationFeedbackTypeSuccess;
        if (type == 1) t = UINotificationFeedbackTypeWarning;
        else if (type == 2) t = UINotificationFeedbackTypeError;
        UINotificationFeedbackGenerator *g = [[UINotificationFeedbackGenerator alloc] init];
        [g prepare];
        [g notificationOccurred:t];
    });
}

}
