// Finds the main subjects (people, animals, objects) in a picture with Apple Vision.
// Needs iOS 17 or newer. The app falls back to a soft relief when this returns 0 or less.
#import <Foundation/Foundation.h>
#import <CoreGraphics/CoreGraphics.h>
#import <CoreVideo/CoreVideo.h>
#import <Vision/Vision.h>
#include <algorithm>

// Link the frameworks without needing any Xcode project settings.
asm(".linker_option \"-framework\", \"Vision\"");
asm(".linker_option \"-framework\", \"CoreVideo\"");

// rgba: top row first, width * height * 4 bytes. outMask: width * height bytes (0 = background).
// Returns 1 = subjects found, 0 = none found, -1 = iOS too old, -2 = error.
extern "C" int ScanTo3D_SubjectMask(const uint8_t* rgba, int width, int height, uint8_t* outMask)
{
    if (!rgba || !outMask || width <= 0 || height <= 0) return -2;
    if (@available(iOS 17.0, macOS 14.0, *))
    {
        @autoreleasepool
        {
            CFDataRef data = CFDataCreate(NULL, rgba, (CFIndex)width * height * 4);
            CGDataProviderRef provider = CGDataProviderCreateWithCFData(data);
            CGColorSpaceRef space = CGColorSpaceCreateWithName(kCGColorSpaceSRGB);
            CGImageRef image = CGImageCreate(width, height, 8, 32, (size_t)width * 4, space,
                (CGBitmapInfo)kCGImageAlphaNoneSkipLast, provider, NULL, false, kCGRenderingIntentDefault);
            CGColorSpaceRelease(space);
            CGDataProviderRelease(provider);
            CFRelease(data);
            if (!image) return -2;

            int result = -2;
            VNImageRequestHandler* handler = [[VNImageRequestHandler alloc] initWithCGImage:image options:@{}];
            VNGenerateForegroundInstanceMaskRequest* request = [[VNGenerateForegroundInstanceMaskRequest alloc] init];
            NSError* error = nil;
            if ([handler performRequests:@[request] error:&error])
            {
                VNInstanceMaskObservation* found = request.results.firstObject;
                if (!found || found.allInstances.count == 0)
                {
                    result = 0;
                }
                else
                {
                    CVPixelBufferRef mask = [found generateScaledMaskForImageForInstances:found.allInstances
                                                                       fromRequestHandler:handler error:&error];
                    if (mask)
                    {
                        if (CVPixelBufferGetPixelFormatType(mask) == kCVPixelFormatType_OneComponent32Float)
                        {
                            CVPixelBufferLockBaseAddress(mask, kCVPixelBufferLock_ReadOnly);
                            const uint8_t* base = (const uint8_t*)CVPixelBufferGetBaseAddress(mask);
                            const size_t stride = CVPixelBufferGetBytesPerRow(mask);
                            const int mw = (int)CVPixelBufferGetWidth(mask);
                            const int mh = (int)CVPixelBufferGetHeight(mask);
                            for (int y = 0; y < height; y++)
                            {
                                const float* row = (const float*)(base + stride * (size_t)((int64_t)y * mh / height));
                                for (int x = 0; x < width; x++)
                                {
                                    float v = row[(int64_t)x * mw / width];
                                    outMask[y * width + x] = (uint8_t)(std::min(1.0f, std::max(0.0f, v)) * 255.0f);
                                }
                            }
                            CVPixelBufferUnlockBaseAddress(mask, kCVPixelBufferLock_ReadOnly);
                            result = 1;
                        }
                        CVPixelBufferRelease(mask);
                    }
                }
            }
            if (error) NSLog(@"ScanTo3D: Vision error: %@", error);
            CGImageRelease(image);
#if !__has_feature(objc_arc)
            [request release];
            [handler release];
#endif
            return result;
        }
    }
    return -1;
}
