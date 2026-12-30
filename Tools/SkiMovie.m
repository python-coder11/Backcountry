// Offline encoder. Each input frame contains bottom-up RGBA followed by 48 kHz stereo float PCM.
#import <AVFoundation/AVFoundation.h>
#import <unistd.h>

static BOOL ready(AVAssetWriterInput *input, AVAssetWriter *writer) {
    for (int i = 0; i < 15000 && writer.status == AVAssetWriterStatusWriting; i++) {
        if (input.readyForMoreMediaData) return YES;
        usleep(2000);
    }
    NSLog(@"Timeout waiting for %@", input.mediaType); return NO;
}

int main(int argc, const char **argv) {
    @autoreleasepool {
        if (argc != 6) return 1;
        int w = atoi(argv[2]), h = atoi(argv[3]), fps = atoi(argv[4]), frames = atoi(argv[5]);
        if (!((w == 3840 && h == 2160) || (w == 1920 && h == 1080)) ||
            (fps != 24 && fps != 30 && fps != 60) || frames < 1) return 1;
        NSURL *url = [NSURL fileURLWithPath:@(argv[1])];
        NSError *error = nil;
        AVAssetWriter *writer = [AVAssetWriter assetWriterWithURL:url fileType:AVFileTypeQuickTimeMovie error:&error];
        if (!writer) { NSLog(@"%@", error); return 1; }
        NSDictionary *settings = @{
            AVVideoCodecKey: AVVideoCodecTypeHEVC, AVVideoWidthKey: @(w), AVVideoHeightKey: @(h),
            AVVideoColorPropertiesKey: @{AVVideoColorPrimariesKey:AVVideoColorPrimaries_ITU_R_709_2,
                AVVideoTransferFunctionKey:AVVideoTransferFunction_ITU_R_709_2,
                AVVideoYCbCrMatrixKey:AVVideoYCbCrMatrix_ITU_R_709_2},
            AVVideoCompressionPropertiesKey: @{AVVideoAverageBitRateKey: @(w * h * (fps == 60 ? 12 : 8)),
                AVVideoAllowFrameReorderingKey: @NO, AVVideoExpectedSourceFrameRateKey: @(fps)}
        };
        AVAssetWriterInput *video = [AVAssetWriterInput assetWriterInputWithMediaType:AVMediaTypeVideo outputSettings:settings];
        AVAssetWriterInputPixelBufferAdaptor *pixels = [AVAssetWriterInputPixelBufferAdaptor
            assetWriterInputPixelBufferAdaptorWithAssetWriterInput:video sourcePixelBufferAttributes:@{
                (id)kCVPixelBufferPixelFormatTypeKey: @(kCVPixelFormatType_32BGRA),
                (id)kCVPixelBufferWidthKey: @(w), (id)kCVPixelBufferHeightKey: @(h)}];
        AudioStreamBasicDescription pcm = {48000, kAudioFormatLinearPCM, kAudioFormatFlagIsFloat | kAudioFormatFlagIsPacked, 8, 1, 8, 2, 32, 0};
        CMAudioFormatDescriptionRef format = NULL;
        if (CMAudioFormatDescriptionCreate(NULL, &pcm, 0, NULL, 0, NULL, NULL, &format)) return 1;
        AVAssetWriterInput *audio = [AVAssetWriterInput assetWriterInputWithMediaType:AVMediaTypeAudio
            outputSettings:@{AVFormatIDKey:@(kAudioFormatMPEG4AAC), AVSampleRateKey:@48000,
                AVNumberOfChannelsKey:@2, AVEncoderBitRateKey:@192000} sourceFormatHint:format];
        // Keep codec lookahead below the audio interleave window. Both inputs still wait for every sample.
        video.expectsMediaDataInRealTime = YES;
        audio.expectsMediaDataInRealTime = YES;
        [writer addInput:video];
        [writer addInput:audio];
        if (![writer startWriting]) { NSLog(@"%@", writer.error); return 1; }
        [writer startSessionAtSourceTime:kCMTimeZero];
        int samples = 48000 / fps;
        uint32_t *image = malloc(w * h * 4);
        if (!image) return 1;
        for (int n = 0; n < frames; n++) @autoreleasepool {
            if (fread(image, 4, w*h, stdin) != w*h) return 2;
            if (!ready(video, writer)) { NSLog(@"%@", writer.error); return 3; }
            CVPixelBufferRef buffer = NULL;
            if (CVPixelBufferPoolCreatePixelBuffer(NULL, pixels.pixelBufferPool, &buffer)) return 4;
            CVPixelBufferLockBaseAddress(buffer, 0);
            for (int y = 0; y < h; y++) {
                uint32_t *dst = CVPixelBufferGetBaseAddress(buffer) + CVPixelBufferGetBytesPerRow(buffer)*y;
                uint32_t *src = image + (h-1-y)*w;
                for (int x = 0; x < w; x++) {
                    uint32_t p = src[x];
                    dst[x] = (p & 0xff00ff00) | ((p & 255) << 16) | ((p >> 16) & 255);
                }
            }
            CVPixelBufferUnlockBaseAddress(buffer, 0);
            BOOL ok = [pixels appendPixelBuffer:buffer withPresentationTime:CMTimeMake(n, fps)];
            CVPixelBufferRelease(buffer);
            if (!ok || !ready(audio, writer)) { NSLog(@"%@", writer.error); return 5; }
            void *data = malloc(samples*8);
            if (!data || fread(data, 8, samples, stdin) != samples) return 6;
            CMBlockBufferRef block = NULL;
            if (CMBlockBufferCreateWithMemoryBlock(NULL, data, samples*8, kCFAllocatorMalloc, NULL, 0, samples*8, 0, &block)) return 7;
            CMSampleBufferRef sound = NULL;
            CMSampleTimingInfo timing = { CMTimeMake(1,48000), CMTimeMake(n,fps), kCMTimeInvalid };
            size_t size = 8;
            if (CMSampleBufferCreateReady(NULL, block, format, samples, 1, &timing, 1, &size, &sound)) return 8;
            ok = [audio appendSampleBuffer:sound];
            CFRelease(sound);
            CFRelease(block);
            if (!ok) { NSLog(@"%@", writer.error); return 9; }
        }
        free(image);
        CFRelease(format);
        [video markAsFinished];
        [audio markAsFinished];
        dispatch_semaphore_t done = dispatch_semaphore_create(0);
        [writer finishWritingWithCompletionHandler:^{ dispatch_semaphore_signal(done); }];
        if (dispatch_semaphore_wait(done, dispatch_time(DISPATCH_TIME_NOW, 60*NSEC_PER_SEC))) return 10;
        if (writer.status != AVAssetWriterStatusCompleted) { NSLog(@"%@", writer.error); return 11; }
        return 0;
    }
}
