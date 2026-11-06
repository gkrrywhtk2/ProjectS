#import <UIKit/UIKit.h>
#include "Unity/UnityInterface.h"

#if PROJECTS_GOOGLE_SIGN_IN
#import <GoogleSignIn/GoogleSignIn.h>
#import "PluginBase/AppDelegateListener.h"
#endif

typedef void (*ProjectSGoogleResult)(int, const char *);
typedef void (*ProjectSGoogleTap)(int);

#if PROJECTS_GOOGLE_SIGN_IN
@interface ProjectSGoogleBridge : NSObject <AppDelegateListener>
@property(nonatomic, strong) GIDSignInButton *button;
@property(nonatomic) int owner;
@property(nonatomic, assign) ProjectSGoogleTap tap;
@end

@implementation ProjectSGoogleBridge
- (void)onOpenURL:(NSNotification *)notification {
    NSURL *url = notification.userInfo[@"url"];
    if (url) [[GIDSignIn sharedInstance] handleURL:url];
}
- (void)buttonTapped {
    if (self.tap) self.tap(self.owner);
}
@end

static ProjectSGoogleBridge *GoogleBridge() {
    static ProjectSGoogleBridge *instance;
    if (!instance) {
        instance = [ProjectSGoogleBridge new];
        UnityRegisterAppDelegateListener(instance);
    }
    return instance;
}
#endif

extern "C" {
int ProjectSGoogleIsConfigured() {
#if PROJECTS_GOOGLE_SIGN_IN
    NSDictionary *info = NSBundle.mainBundle.infoDictionary;
    return [info[@"GIDClientID"] length] > 0 && [info[@"GIDServerClientID"] length] > 0;
#else
    return 0;
#endif
}

void ProjectSGoogleSignOut() {
#if PROJECTS_GOOGLE_SIGN_IN
    [GIDSignIn.sharedInstance signOut];
#endif
}

void ProjectSGoogleAuthorize(const char *nonce, ProjectSGoogleResult callback) {
#if PROJECTS_GOOGLE_SIGN_IN
    GoogleBridge();
    UIViewController *controller = UnityGetGLView().window.rootViewController;
    while (controller.presentedViewController) controller = controller.presentedViewController;
    if (!controller || !nonce || !ProjectSGoogleIsConfigured()) {
        callback(2, NULL);
        return;
    }

    GIDSignIn *signIn = GIDSignIn.sharedInstance;
    [signIn signOut];
    [signIn signInWithPresentingViewController:controller hint:nil additionalScopes:nil nonce:@(nonce)
        completion:^(GIDSignInResult *result, NSError *error) {
            NSString *token = result.user.idToken.tokenString;
            BOOL cancelled = [error.domain isEqualToString:kGIDSignInErrorDomain]
                && error.code == kGIDSignInErrorCodeCanceled;
            [signIn signOut];
            callback(cancelled ? 1 : token.length && !error ? 0 : 2, token.UTF8String);
        }];
#else
    callback(2, NULL);
#endif
}

void ProjectSGooglePlaceButton(int owner, float x, float y, float width, float height, ProjectSGoogleTap callback) {
#if PROJECTS_GOOGLE_SIGN_IN
    UIView *view = UnityGetGLView();
    if (!view || !view.window) return;
    ProjectSGoogleBridge *bridge = GoogleBridge();
    if (!bridge.button || bridge.button.superview != view) {
        [bridge.button removeFromSuperview];
        bridge.button = [[GIDSignInButton alloc] initWithFrame:CGRectZero];
        bridge.button.style = kGIDSignInButtonStyleWide;
        [bridge.button addTarget:bridge action:@selector(buttonTapped) forControlEvents:UIControlEventTouchUpInside];
        [view addSubview:bridge.button];
    }
    bridge.owner = owner;
    bridge.tap = callback;
    CGSize size = view.bounds.size;
    bridge.button.frame = CGRectMake(x * size.width, y * size.height, width * size.width, height * size.height);
#endif
}

void ProjectSGoogleHideButton(int owner) {
#if PROJECTS_GOOGLE_SIGN_IN
    ProjectSGoogleBridge *bridge = GoogleBridge();
    if (bridge.owner != owner) return;
    [bridge.button removeFromSuperview];
    bridge.button = nil;
    bridge.tap = NULL;
#endif
}
}
