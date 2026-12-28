// Asks the CharacterClassifier model which character is in a picture. Needs iOS 17 or newer.
#import <Foundation/Foundation.h>
#import <CoreGraphics/CoreGraphics.h>
#import <CoreML/CoreML.h>
#import <Vision/Vision.h>

asm(".linker_option \"-framework\", \"CoreML\"");
asm(".linker_option \"-framework\", \"Vision\"");

static VNCoreMLModel* savedModel = nil;   // loaded once, then used again

static VNCoreMLModel* LoadModel(const char* path)
{
    if (savedModel) return savedModel;
    NSError* error = nil;
    NSURL* file = [NSURL fileURLWithPath:[NSString stringWithUTF8String:path]];
    NSURL* compiled = [MLModel compileModelAtURL:file error:&error];
    MLModel* model = compiled ? [MLModel modelWithContentsOfURL:compiled error:&error] : nil;
    VNCoreMLModel* result = model ? [VNCoreMLModel modelForMLModel:model error:&error] : nil;
    if (!result) NSLog(@"CharacterClassifier: could not load the model: %@", error);
#if !__has_feature(objc_arc)
    [result retain];
#endif
    savedModel = result;
    return savedModel;
}

// rgba: top row first, width * height * 4 bytes.
// Fills in the best label and how sure the model is (0 to 1). Returns 1 = ok, 0 = problem.
extern "C" int ScanTo3D_Classify(const char* modelPath, const uint8_t* rgba, int width, int height,
                                 char* outLabel, int labelSize, float* outConfidence)
{
    if (!modelPath || !rgba || !outLabel || !outConfidence || width <= 0 || height <= 0 || labelSize <= 0) return 0;
    @autoreleasepool
    {
        VNCoreMLModel* model = LoadModel(modelPath);
        if (!model) return 0;

        CFDataRef data = CFDataCreate(NULL, rgba, (CFIndex)width * height * 4);
        CGDataProviderRef provider = CGDataProviderCreateWithCFData(data);
        CGColorSpaceRef space = CGColorSpaceCreateWithName(kCGColorSpaceSRGB);
        CGImageRef image = CGImageCreate(width, height, 8, 32, (size_t)width * 4, space,
            (CGBitmapInfo)kCGImageAlphaNoneSkipLast, provider, NULL, false, kCGRenderingIntentDefault);
        CGColorSpaceRelease(space);
        CGDataProviderRelease(provider);
        CFRelease(data);
        if (!image) return 0;

        int ok = 0;
        NSError* error = nil;
        VNCoreMLRequest* request = [[VNCoreMLRequest alloc] initWithModel:model];
        request.imageCropAndScaleOption = VNImageCropAndScaleOptionCenterCrop;
        VNImageRequestHandler* handler = [[VNImageRequestHandler alloc] initWithCGImage:image options:@{}];
        if ([handler performRequests:@[request] error:&error])
        {
            VNClassificationObservation* best = (VNClassificationObservation*)request.results.firstObject;
            if ([best isKindOfClass:[VNClassificationObservation class]])
            {
                strlcpy(outLabel, best.identifier.UTF8String, labelSize);
                *outConfidence = best.confidence;
                ok = 1;
            }
        }
        if (error) NSLog(@"CharacterClassifier: %@", error);
        CGImageRelease(image);
#if !__has_feature(objc_arc)
        [request release];
        [handler release];
#endif
        return ok;
    }
}
