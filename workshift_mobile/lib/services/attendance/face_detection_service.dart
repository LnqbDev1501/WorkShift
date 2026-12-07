import 'dart:io';
import 'dart:math' as math;
import 'package:camera/camera.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter/services.dart';
import 'package:google_mlkit_face_detection/google_mlkit_face_detection.dart';

/// Normalized facial detection metrics extracted from a single camera frame.
class DetectedFaceInfo {
  final int? trackingId;
  final double centerXRatio;
  final double centerYRatio;
  final double faceWidthRatio;
  final double? smilingProbability;
  final double? leftEyeOpenProbability;
  final double? rightEyeOpenProbability;
  final double? headEulerAngleX;
  final double? headEulerAngleY;
  final double? headEulerAngleZ;

  const DetectedFaceInfo({
    required this.trackingId,
    required this.centerXRatio,
    required this.centerYRatio,
    required this.faceWidthRatio,
    required this.smilingProbability,
    required this.leftEyeOpenProbability,
    required this.rightEyeOpenProbability,
    required this.headEulerAngleX,
    required this.headEulerAngleY,
    required this.headEulerAngleZ,
  });
}

/// Result of checking whether a detected face is properly sized and centered.
class FacePlacementResult {
  final bool isValid;
  final String? promptMessage;

  const FacePlacementResult({required this.isValid, this.promptMessage});
}

/// Result of evaluating a single liveness challenge against a detected face.
class FaceChallengeEvalResult {
  final bool isPassed;
  final double confidence;
  final String? promptMessage;
  final bool hasSeenEyesOpen;

  const FaceChallengeEvalResult({
    required this.isPassed,
    required this.confidence,
    this.promptMessage,
    required this.hasSeenEyesOpen,
  });
}

/// Encapsulates Google ML Kit FaceDetector initialization, camera frame conversion,
/// rotation normalization, and disposal so controllers only consume detection results.
class FaceDetectionService {
  FaceDetector? _faceDetector;

  bool get isInitialized => _faceDetector != null;

  static const Map<DeviceOrientation, int> _orientations = {
    DeviceOrientation.portraitUp: 0,
    DeviceOrientation.landscapeLeft: 90,
    DeviceOrientation.portraitDown: 180,
    DeviceOrientation.landscapeRight: 270,
  };

  void init() {
    _faceDetector?.close();
    _faceDetector = FaceDetector(
      options: FaceDetectorOptions(
        enableClassification: true, // Necessary for blink and smile detection
        enableLandmarks: true,
        enableTracking: true, // Assigns unique trackingId to continuous face
        minFaceSize: 0.1,
        performanceMode: FaceDetectorMode.accurate,
      ),
    );
  }

  Future<List<DetectedFaceInfo>?> detectFacesFromCameraImage({
    required CameraImage image,
    required CameraDescription camera,
    required DeviceOrientation deviceOrientation,
  }) async {
    final detector = _faceDetector;
    if (detector == null) return null;

    final inputImage = inputImageFromCameraImage(
      image: image,
      camera: camera,
      deviceOrientation: deviceOrientation,
    );
    if (inputImage == null) return null;

    final faces = await detector.processImage(inputImage);
    if (faces.isEmpty) return const [];

    final rawWidth = inputImage.metadata?.size.width ?? 1.0;
    final rawHeight = inputImage.metadata?.size.height ?? 1.0;
    final rotation = inputImage.metadata?.rotation;
    final (actualWidth, actualHeight) = resolveOrientedDimensions(
      rawWidth: rawWidth,
      rawHeight: rawHeight,
      rotation: rotation,
    );

    return faces
        .map(
          (face) => DetectedFaceInfo(
            trackingId: face.trackingId,
            centerXRatio: face.boundingBox.center.dx / actualWidth,
            centerYRatio: face.boundingBox.center.dy / actualHeight,
            faceWidthRatio: face.boundingBox.width / actualWidth,
            smilingProbability: face.smilingProbability,
            leftEyeOpenProbability: face.leftEyeOpenProbability,
            rightEyeOpenProbability: face.rightEyeOpenProbability,
            headEulerAngleX: face.headEulerAngleX,
            headEulerAngleY: face.headEulerAngleY,
            headEulerAngleZ: face.headEulerAngleZ,
          ),
        )
        .toList(growable: false);
  }

  @visibleForTesting
  static (double, double) resolveOrientedDimensions({
    required double rawWidth,
    required double rawHeight,
    required InputImageRotation? rotation,
  }) {
    final safeWidth = rawWidth > 0 ? rawWidth : 1.0;
    final safeHeight = rawHeight > 0 ? rawHeight : 1.0;
    final isRotated =
        rotation == InputImageRotation.rotation90deg ||
        rotation == InputImageRotation.rotation270deg;
    return isRotated ? (safeHeight, safeWidth) : (safeWidth, safeHeight);
  }

  @visibleForTesting
  static int? computeAndroidRotationCompensation({
    required int sensorOrientation,
    required DeviceOrientation deviceOrientation,
    required CameraLensDirection lensDirection,
  }) {
    final orientationDegrees = _orientations[deviceOrientation];
    if (orientationDegrees == null) return null;
    if (lensDirection == CameraLensDirection.front) {
      return (sensorOrientation + orientationDegrees) % 360;
    }
    return (sensorOrientation - orientationDegrees + 360) % 360;
  }

  InputImage? inputImageFromCameraImage({
    required CameraImage image,
    required CameraDescription camera,
    required DeviceOrientation deviceOrientation,
  }) {
    final sensorOrientation = camera.sensorOrientation;
    InputImageRotation? rotation;

    if (Platform.isAndroid) {
      final rotationCompensation = computeAndroidRotationCompensation(
        sensorOrientation: sensorOrientation,
        deviceOrientation: deviceOrientation,
        lensDirection: camera.lensDirection,
      );
      if (rotationCompensation == null) return null;
      rotation = InputImageRotationValue.fromRawValue(rotationCompensation);
    } else {
      rotation = InputImageRotationValue.fromRawValue(sensorOrientation);
    }
    if (rotation == null) return null;

    final format = InputImageFormatValue.fromRawValue(image.format.raw);
    if (format == null) return null;

    Uint8List bytes;
    if (image.planes.length == 1) {
      bytes = image.planes.first.bytes;
    } else {
      final WriteBuffer allBytes = WriteBuffer();
      for (final Plane plane in image.planes) {
        allBytes.putUint8List(plane.bytes);
      }
      bytes = allBytes.done().buffer.asUint8List();
    }

    return InputImage.fromBytes(
      bytes: bytes,
      metadata: InputImageMetadata(
        size: Size(image.width.toDouble(), image.height.toDouble()),
        rotation: rotation,
        format: format,
        bytesPerRow: image.planes.first.bytesPerRow,
      ),
    );
  }

  /// Validates face distance and centering inside the oval guide frame.
  static FacePlacementResult validateFacePlacement(DetectedFaceInfo face) {
    if (face.faceWidthRatio < 0.15) {
      return const FacePlacementResult(
        isValid: false,
        promptMessage: 'Please move closer to the camera',
      );
    }
    if (face.faceWidthRatio > 0.90) {
      return const FacePlacementResult(
        isValid: false,
        promptMessage: 'Please step back slightly',
      );
    }
    if (face.centerXRatio < 0.15 ||
        face.centerXRatio > 0.85 ||
        face.centerYRatio < 0.15 ||
        face.centerYRatio > 0.85) {
      return const FacePlacementResult(
        isValid: false,
        promptMessage: 'Please align your face inside the oval frame',
      );
    }
    return const FacePlacementResult(isValid: true);
  }

  /// Evaluates a liveness challenge action against normalized face metrics.
  static FaceChallengeEvalResult evaluateChallenge({
    required DetectedFaceInfo face,
    required String action,
    bool requireEyesOpenBeforeBlink = false,
    bool hasSeenEyesOpen = false,
    bool useDetailedConfidenceScoring = false,
  }) {
    final normalizedAction = action.toUpperCase();
    final smile = face.smilingProbability;
    final leftEye = face.leftEyeOpenProbability;
    final rightEye = face.rightEyeOpenProbability;
    final eulerY = face.headEulerAngleY ?? 0.0;
    final eulerX = face.headEulerAngleX ?? 0.0;
    final eulerZ = face.headEulerAngleZ ?? 0.0;

    bool isPassed = false;
    double score = useDetailedConfidenceScoring ? 0.0 : 0.95;
    String? prompt;
    bool nextHasSeenEyesOpen = hasSeenEyesOpen;

    switch (normalizedAction) {
      case 'BLINK':
        if (requireEyesOpenBeforeBlink) {
          if (leftEye != null &&
              rightEye != null &&
              leftEye > 0.65 &&
              rightEye > 0.65) {
            nextHasSeenEyesOpen = true;
          }
          if (nextHasSeenEyesOpen &&
              leftEye != null &&
              rightEye != null &&
              leftEye < 0.20 &&
              rightEye < 0.20) {
            isPassed = true;
          } else {
            prompt = !nextHasSeenEyesOpen
                ? 'Keep eyes open, then blink'
                : 'Now blink your eyes';
          }
        } else {
          if (leftEye != null &&
              rightEye != null &&
              leftEye < 0.20 &&
              rightEye < 0.20) {
            isPassed = true;
          } else {
            prompt = 'Please blink your eyes';
          }
        }
        if (isPassed) {
          if (useDetailedConfidenceScoring) {
            final closedLeft = 1.0 - (leftEye ?? 0.0);
            final closedRight = 1.0 - (rightEye ?? 0.0);
            score = ((closedLeft + closedRight) / 2).clamp(0.0, 1.0);
          } else {
            final eyeVal = math.min(leftEye ?? 0.0, rightEye ?? 0.0);
            score = (1.0 - eyeVal).clamp(0.65, 1.0);
          }
        }
        break;

      case 'SMILE':
        if (smile != null && smile > 0.50) {
          isPassed = true;
          score = useDetailedConfidenceScoring
              ? smile.clamp(0.0, 1.0)
              : smile.clamp(0.60, 1.0);
        } else {
          prompt = 'Please smile at the camera';
        }
        break;

      case 'TURN_LEFT':
        if (eulerY > 10) {
          isPassed = true;
          if (useDetailedConfidenceScoring) {
            score = (eulerY / 45.0).clamp(0.0, 1.0);
          }
        } else {
          prompt = 'Turn head to the left';
        }
        break;

      case 'TURN_RIGHT':
        if (eulerY < -10) {
          isPassed = true;
          if (useDetailedConfidenceScoring) {
            score = (eulerY.abs() / 45.0).clamp(0.0, 1.0);
          }
        } else {
          prompt = 'Turn head to the right';
        }
        break;

      case 'NOD':
        if (eulerX < -10) {
          isPassed = true;
          if (useDetailedConfidenceScoring) {
            score = (eulerX.abs() / 30.0).clamp(0.0, 1.0);
          }
        } else {
          prompt = 'Please nod your head slightly';
        }
        break;

      case 'LOOK_STRAIGHT':
      default:
        if (eulerY.abs() < 10 && eulerZ.abs() < 10) {
          isPassed = true;
          if (useDetailedConfidenceScoring) {
            final straightness = 1.0 - ((eulerY.abs() + eulerZ.abs()) / 20.0);
            score = straightness.clamp(0.0, 1.0);
          }
        } else {
          prompt = 'Look straight at the camera';
        }
        break;
    }

    return FaceChallengeEvalResult(
      isPassed: isPassed,
      confidence: score,
      promptMessage: prompt,
      hasSeenEyesOpen: nextHasSeenEyesOpen,
    );
  }

  Future<void> dispose() async {
    await _faceDetector?.close();
    _faceDetector = null;
  }
}
