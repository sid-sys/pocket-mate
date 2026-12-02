// iPhone "Allow tracking?" question (App Tracking Transparency). Called from Ads.cs.
// Status numbers: 0 not asked yet, 1 restricted, 2 denied, 3 allowed.
#import <Foundation/Foundation.h>
#import <AppTrackingTransparency/AppTrackingTransparency.h>

extern "C" {
    int PM_TrackingStatus()
    {
        if (@available(iOS 14, *))
            return (int)[ATTrackingManager trackingAuthorizationStatus];
        return 3; // older iOS has no question
    }

    void PM_RequestTracking()
    {
        if (@available(iOS 14, *))
        {
            dispatch_async(dispatch_get_main_queue(), ^{
                [ATTrackingManager requestTrackingAuthorizationWithCompletionHandler:^(ATTrackingManagerAuthorizationStatus status) {}];
            });
        }
    }
}
