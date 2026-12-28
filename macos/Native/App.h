#import "Paw.h"

#ifdef PAW_PACKS
@interface PCUpdates : NSObject
@property (nonatomic, readonly) NSPanel *panel;
@property (nonatomic, readonly) BOOL available, companions, appAvailable, busy;
@property (nonatomic, copy) void (^availabilityChanged)(BOOL);
- (instancetype)initWithModel:(PCModel *)model bridge:(PawUpdate)bridge;
- (void)schedule;
- (void)show;
- (void)checkCompanions:(BOOL)companions;
- (void)offerOnOpen;
- (void)stop;
@end
#endif

@interface PCApp : NSObject <NSApplicationDelegate,PCStudioHost,NSMenuDelegate>
@property (nonatomic) PawTick next;
#ifdef PAW_PACKS
@property (nonatomic) PawPacks packs;
@property (nonatomic) PawUpdate update;
@property (nonatomic, readonly) PCUpdates *updates;
- (BOOL)pollPackages;
- (BOOL)importPack:(NSString *)path;
- (NSString *)companionDirectory;
#endif
@property (nonatomic) BOOL testing;
@property (nonatomic) int result;
@property (nonatomic, readonly) PCModel *model;
@property (nonatomic, readonly) PCSound *sound;
@property (nonatomic, readonly) PCStudio *studio;
@property (nonatomic, readonly) PCOverlay *pet, *rear, *accessory;
@property (nonatomic, readonly) NSStatusItem *item;
@property (nonatomic, readonly) NSInteger frames;
- (void)open;
- (void)flipStudio;
- (void)drawAt:(CFTimeInterval)now;
- (void)finishTest:(int)result;
@end

@interface PCApp (Smoke)
- (void)smoke;
@end
