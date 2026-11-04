#import <AuthenticationServices/AuthenticationServices.h>
#import <Security/Security.h>
#import <UIKit/UIKit.h>

extern "C" UIView *UnityGetGLView(void);
typedef void (*ProjectSAppleResult)(int, const char *, const char *, const char *, const char *);
typedef void (*ProjectSAppleTap)(int);

@interface ProjectSAppleBridge : NSObject <ASAuthorizationControllerDelegate, ASAuthorizationControllerPresentationContextProviding>
@property(nonatomic, strong) ASAuthorizationController *controller;
@property(nonatomic, copy) NSString *state;
@property(nonatomic, assign) ProjectSAppleResult result;
@property(nonatomic, strong) ASAuthorizationAppleIDButton *button;
@property(nonatomic, assign) ProjectSAppleTap tap;
@property(nonatomic, assign) int owner;
@end

@implementation ProjectSAppleBridge
- (ASPresentationAnchor)presentationAnchorForAuthorizationController:(ASAuthorizationController *)controller {
    return UnityGetGLView().window;
}
- (void)finish:(int)status credential:(ASAuthorizationAppleIDCredential *)credential {
    ProjectSAppleResult callback = self.result;
    self.result = NULL;
    self.controller = nil;
    self.state = nil;
    if (!callback) return;
    NSString *token = credential.identityToken ? [[NSString alloc] initWithData:credential.identityToken encoding:NSUTF8StringEncoding] : nil;
    NSString *code = credential.authorizationCode ? [[NSString alloc] initWithData:credential.authorizationCode encoding:NSUTF8StringEncoding] : nil;
    callback(status, token.UTF8String, code.UTF8String, credential.user.UTF8String, credential.state.UTF8String);
}
- (void)authorizationController:(ASAuthorizationController *)controller didCompleteWithAuthorization:(ASAuthorization *)authorization {
    ASAuthorizationAppleIDCredential *credential = (ASAuthorizationAppleIDCredential *)authorization.credential;
    BOOL valid = [credential isKindOfClass:ASAuthorizationAppleIDCredential.class] && [self.state isEqualToString:credential.state];
    [self finish:valid ? 0 : 2 credential:valid ? credential : nil];
}
- (void)authorizationController:(ASAuthorizationController *)controller didCompleteWithError:(NSError *)error {
    BOOL cancelled = [error.domain isEqualToString:ASAuthorizationErrorDomain] && error.code == ASAuthorizationErrorCanceled;
    [self finish:cancelled ? 1 : 2 credential:nil];
}
- (void)buttonTapped {
    if (self.tap) self.tap(self.owner);
}
@end

static ProjectSAppleBridge *Bridge() {
    static ProjectSAppleBridge *instance;
    if (!instance) instance = [ProjectSAppleBridge new];
    return instance;
}

static NSMutableDictionary *KeychainQuery(const char *key) {
    return [@{(__bridge id)kSecClass: (__bridge id)kSecClassGenericPassword,
              (__bridge id)kSecAttrService: @"ProjectS.AppleSession",
              (__bridge id)kSecAttrAccount: @(key)} mutableCopy];
}

extern "C" {
void ProjectSAppleAuthorize(const char *nonce, const char *state, ProjectSAppleResult callback) {
    ProjectSAppleBridge *bridge = Bridge();
    if (bridge.controller || !UnityGetGLView().window) {
        callback(2, NULL, NULL, NULL, NULL);
        return;
    }
    ASAuthorizationAppleIDRequest *request = [[ASAuthorizationAppleIDProvider new] createRequest];
    request.nonce = @(nonce);
    request.state = @(state);
    bridge.state = request.state;
    bridge.result = callback;
    bridge.controller = [[ASAuthorizationController alloc] initWithAuthorizationRequests:@[request]];
    bridge.controller.delegate = bridge;
    bridge.controller.presentationContextProvider = bridge;
    [bridge.controller performRequests];
}

void ProjectSAppleCredentialState(const char *user, ProjectSAppleResult callback) {
    [[ASAuthorizationAppleIDProvider new] getCredentialStateForUserID:@(user)
        completion:^(ASAuthorizationAppleIDProviderCredentialState state, NSError *error) {
        dispatch_async(dispatch_get_main_queue(), ^{
            callback(error ? 2 : state == ASAuthorizationAppleIDProviderCredentialAuthorized ? 0 : 1,
                     NULL, NULL, NULL, NULL);
        });
    }];
}

void ProjectSApplePlaceButton(int owner, float x, float y, float width, float height, ProjectSAppleTap callback) {
    UIView *view = UnityGetGLView();
    if (!view || !view.window) return;
    ProjectSAppleBridge *bridge = Bridge();
    if (!bridge.button || bridge.button.superview != view) {
        [bridge.button removeFromSuperview];
        bridge.button = [[ASAuthorizationAppleIDButton alloc] initWithAuthorizationButtonType:ASAuthorizationAppleIDButtonTypeSignIn
                                                                             authorizationButtonStyle:ASAuthorizationAppleIDButtonStyleWhiteOutline];
        [bridge.button addTarget:bridge action:@selector(buttonTapped) forControlEvents:UIControlEventTouchUpInside];
        [view addSubview:bridge.button];
    }
    bridge.owner = owner;
    bridge.tap = callback;
    CGSize size = view.bounds.size;
    bridge.button.frame = CGRectMake(x * size.width, y * size.height, width * size.width, height * size.height);
}

void ProjectSAppleHideButton(int owner) {
    ProjectSAppleBridge *bridge = Bridge();
    if (bridge.owner != owner) return;
    [bridge.button removeFromSuperview];
    bridge.button = nil;
    bridge.tap = NULL;
}

const char *ProjectSAppleReadKeychain(const char *key) {
    NSMutableDictionary *query = KeychainQuery(key);
    query[(__bridge id)kSecReturnData] = @YES;
    CFTypeRef result = NULL;
    if (SecItemCopyMatching((__bridge CFDictionaryRef)query, &result) != errSecSuccess) return NULL;
    NSString *value = [[NSString alloc] initWithData:CFBridgingRelease(result) encoding:NSUTF8StringEncoding];
    return value.UTF8String ? strdup(value.UTF8String) : NULL;
}

int ProjectSAppleWriteKeychain(const char *key, const char *value) {
    NSMutableDictionary *query = KeychainQuery(key);
    if (!value) {
        OSStatus status = SecItemDelete((__bridge CFDictionaryRef)query);
        return status == errSecSuccess || status == errSecItemNotFound;
    }
    NSData *data = [@(value) dataUsingEncoding:NSUTF8StringEncoding];
    NSDictionary *update = @{(__bridge id)kSecValueData: data};
    OSStatus status = SecItemUpdate((__bridge CFDictionaryRef)query, (__bridge CFDictionaryRef)update);
    if (status == errSecItemNotFound) {
        query[(__bridge id)kSecValueData] = data;
        query[(__bridge id)kSecAttrAccessible] = (__bridge id)kSecAttrAccessibleAfterFirstUnlockThisDeviceOnly;
        status = SecItemAdd((__bridge CFDictionaryRef)query, NULL);
    }
    return status == errSecSuccess;
}
void ProjectSAppleFree(const char *value) { free((void *)value); }
}
