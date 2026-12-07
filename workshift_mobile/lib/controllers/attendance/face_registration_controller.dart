import 'dart:async';
import 'dart:math' as math;
import 'package:camera/camera.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import '../../models/attendance/attendance_model.dart';
import '../../models/attendance/face_registration_model.dart';
import '../../services/attendance/face_detection_service.dart';
import '../../services/attendance/face_registration_service.dart';
import '../../utils/test_face_helper.dart';

class FaceRegistrationController extends ChangeNotifier {
  final FaceRegistrationService _service = FaceRegistrationService();

  bool isSubmitting = false;
  String? errorMessage;

  // Camera Controller & Devices
  CameraController? cameraController;
  CameraDescription? selectedCamera;
  bool isCameraInitialized = false;
  bool isCameraFailed = false;

  // Face Detection Service (ML Kit)
  final FaceDetectionService _faceDetectionService = FaceDetectionService();
  bool _isProcessingFrame = false;
  bool _isStreaming = false;
  bool _stepCooldown = false;

  // Session
  FaceRegistrationSessionModel? registrationSession;
  int remainingSeconds = 90;
  Timer? _countdownTimer;
  Timer? _faceLostTimer;
  DateTime? _resetWarningUntil;

  bool get _isShowingResetWarning =>
      _resetWarningUntil != null &&
      DateTime.now().isBefore(_resetWarningUntil!);

  // Biometrics & Live Challenge Tracking
  int currentChallengeIndex = 0;
  bool isDetecting = false;
  bool isFaceFramedProperly = false;
  DateTime? _challengeHoldStartTime;
  double challengeHoldProgress = 0.0;
  double remainingHoldSeconds = 2.0;
  String detectionStatus = 'Align face in the oval frame...';
  Uint8List? capturedImageBytes;

  // Liveness score tracking: accumulate ML Kit confidence per challenge
  final List<double> _challengeScores = [];
  double _computedLivenessScore = 0.0;

  /// Liveness score computed from ML Kit challenge results (0.0 – 1.0)
  double get computedLivenessScore => _computedLivenessScore;

  // Results
  FaceRegistrationVerifyResult? verifyResult;
  bool isSuccess = false;

  List<FaceChallengeItem> get challenges =>
      registrationSession?.challenges ?? [];

  FaceChallengeItem? get currentChallenge {
    if (challenges.isEmpty) return null;
    if (currentChallengeIndex < challenges.length) {
      return challenges[currentChallengeIndex];
    }
    return challenges.last;
  }

  String? get sessionId => registrationSession?.sessionId;

  /// Compute liveness score from accumulated ML Kit challenge scores.
  /// Returns a value between 0.0 and 1.0.
  double _calculateLivenessScore(List<double> scores) {
    if (scores.isEmpty) return 0.0;
    final avg = scores.reduce((a, b) => a + b) / scores.length;
    return double.parse(avg.toStringAsFixed(4));
  }

  /// Initialize Face Registration flow
  Future<void> initialize() async {
    errorMessage = null;
    isCameraFailed = false;
    _challengeScores.clear();
    _computedLivenessScore = 0.0;
    notifyListeners();

    if (!kIsWeb) {
      _faceDetectionService.init();
    }

    try {
      await createSession();
    } catch (e) {
      errorMessage = e.toString();
      notifyListeners();
      return;
    }

    if (!kIsWeb) {
      await initCamera();

      if (isCameraInitialized) {
        await startChallengeDetection();
      }
    } else {
      detectionStatus = 'Web Test Mode: Ready for 1-tap registration';
      notifyListeners();
    }
  }

  /// Initialize Camera: defaults to FRONT camera for selfie biometric
  Future<void> initCamera() async {
    if (kIsWeb) return;

    isCameraInitialized = false;
    isCameraFailed = false;
    notifyListeners();

    try {
      final cameras = await availableCameras();
      if (cameras.isEmpty) {
        isCameraFailed = true;
        errorMessage = 'No camera found on this device.';
        notifyListeners();
        return;
      }

      CameraDescription? targetCam;
      for (final cam in cameras) {
        if (cam.lensDirection == CameraLensDirection.front) {
          targetCam = cam;
          break;
        }
      }
      targetCam ??= cameras.first;
      selectedCamera = targetCam;

      if (cameraController != null) {
        await _stopStream();
        await cameraController!.dispose();
        cameraController = null;
      }

      final isAndroid =
          !kIsWeb && defaultTargetPlatform == TargetPlatform.android;
      final controller = CameraController(
        targetCam,
        ResolutionPreset.medium,
        enableAudio: false,
        imageFormatGroup: isAndroid
            ? ImageFormatGroup.nv21
            : ImageFormatGroup.bgra8888,
      );

      await controller.initialize();
      cameraController = controller;
      isCameraInitialized = true;
    } catch (e) {
      isCameraFailed = true;
      errorMessage = 'Camera initialization failed: $e';
    } finally {
      notifyListeners();
    }
  }

  /// Start Face Detection Stream with Google ML Kit
  Future<void> startChallengeDetection() async {
    if (cameraController == null || !cameraController!.value.isInitialized) {
      return;
    }
    if (_isStreaming) return;

    isDetecting = true;
    currentChallengeIndex = 0;
    detectionStatus =
        currentChallenge?.instruction ?? 'Align face inside oval frame...';
    notifyListeners();

    try {
      _isStreaming = true;
      await cameraController!.startImageStream((CameraImage image) {
        if (!_isProcessingFrame && isDetecting && !isSubmitting && !isSuccess) {
          _processCameraFrame(image);
        }
      });
    } catch (e) {
      debugPrint('Error starting camera image stream: $e');
    }
  }

  /// Helper: Handle face lost or improperly framed.
  /// If face is continuously absent for > 450ms while past Step 1, reset to Step 1.
  void _onFaceLost() {
    isFaceFramedProperly = false;
    if (_challengeHoldStartTime != null) {
      _challengeHoldStartTime = null;
      challengeHoldProgress = 0.0;
      remainingHoldSeconds = 2.0;
    }

    if (currentChallengeIndex > 0 &&
        (_faceLostTimer == null || !_faceLostTimer!.isActive)) {
      _faceLostTimer = Timer(const Duration(milliseconds: 450), () {
        if (!isDetecting || isSubmitting || isSuccess) return;
        HapticFeedback.heavyImpact();
        currentChallengeIndex = 0;
        _challengeScores.clear();
        _challengeHoldStartTime = null;
        challengeHoldProgress = 0.0;
        remainingHoldSeconds = 2.0;
        _resetWarningUntil = DateTime.now().add(
          const Duration(milliseconds: 2500),
        );
        detectionStatus = '⚠️ FACE LOST! Reset to Step 1';
        notifyListeners();
      });
    }
  }

  /// Helper: Handle face properly framed. Cancels any pending reset timer.
  void _onFaceValid() {
    _faceLostTimer?.cancel();
    _faceLostTimer = null;
    isFaceFramedProperly = true;
    _resetWarningUntil = null;
  }

  /// Process camera frame through FaceDetectionService
  Future<void> _processCameraFrame(CameraImage image) async {
    if (_stepCooldown ||
        !_faceDetectionService.isInitialized ||
        selectedCamera == null ||
        cameraController == null) {
      return;
    }
    _isProcessingFrame = true;

    try {
      final faces = await _faceDetectionService.detectFacesFromCameraImage(
        image: image,
        camera: selectedCamera!,
        deviceOrientation: cameraController!.value.deviceOrientation,
      );
      if (faces == null) return;
      if (faces.isEmpty) {
        _onFaceLost();
        if (!_isShowingResetWarning) {
          detectionStatus = 'No face detected. Please face the camera.';
        }
        notifyListeners();
        return;
      }

      // Filter out tiny background faces (width < 10% of frame) to prevent false positives
      final prominentFaces = faces
          .where((f) => f.faceWidthRatio >= 0.10)
          .toList();

      if (prominentFaces.length > 1) {
        _onFaceLost();
        if (!_isShowingResetWarning) {
          detectionStatus =
              'Multiple faces detected. Only one person is allowed.';
        }
        notifyListeners();
        return;
      }

      final face = prominentFaces.isNotEmpty
          ? prominentFaces.first
          : faces.first;

      final placement = FaceDetectionService.validateFacePlacement(face);
      if (!placement.isValid) {
        _onFaceLost();
        if (!_isShowingResetWarning && placement.promptMessage != null) {
          detectionStatus = placement.promptMessage!;
        }
        notifyListeners();
        return;
      }

      // 3. Face framed properly
      _onFaceValid();
      _evaluateChallenge(face);
    } catch (_) {
    } finally {
      _isProcessingFrame = false;
    }
  }

  /// Evaluate user's action against current challenge
  void _evaluateChallenge(DetectedFaceInfo face) {
    final challenge = currentChallenge;
    if (challenge == null) return;

    final action = challenge.action.toUpperCase();
    final eval = FaceDetectionService.evaluateChallenge(
      face: face,
      action: action,
      requireEyesOpenBeforeBlink: false,
      useDetailedConfidenceScoring: true,
    );

    if (eval.isPassed) {
      if (action == 'BLINK') {
        _challengeHoldStartTime = null;
        challengeHoldProgress = 1.0;
        remainingHoldSeconds = 0.0;
        _challengeScores.add(eval.confidence);
        _handleChallengePassed(challenge.action);
        return;
      }

      _challengeHoldStartTime ??= DateTime.now();

      final elapsedMs = DateTime.now()
          .difference(_challengeHoldStartTime!)
          .inMilliseconds;
      const targetHoldMs = 2000;

      challengeHoldProgress = (elapsedMs / targetHoldMs).clamp(0.0, 1.0);
      final remainingSec = math.max(0.0, (targetHoldMs - elapsedMs) / 1000.0);
      remainingHoldSeconds = remainingSec;

      if (elapsedMs >= targetHoldMs) {
        _challengeHoldStartTime = null;
        challengeHoldProgress = 1.0;
        remainingHoldSeconds = 0.0;
        _challengeScores.add(eval.confidence);
        _handleChallengePassed(challenge.action);
      } else {
        detectionStatus =
            '✓ Position held! Keep steady: ${remainingSec.toStringAsFixed(1)}s remaining...';
        notifyListeners();
      }
    } else {
      if (eval.promptMessage != null) {
        detectionStatus = eval.promptMessage!;
      }
      if (_challengeHoldStartTime != null) {
        _challengeHoldStartTime = null;
        challengeHoldProgress = 0.0;
        remainingHoldSeconds = 2.0;
      }
      notifyListeners();
    }
  }

  void _handleChallengePassed(String action) {
    if (_stepCooldown) return;
    _stepCooldown = true;

    _challengeHoldStartTime = null;
    challengeHoldProgress = 1.0;
    remainingHoldSeconds = 0.0;

    detectionStatus = '✓ $action Completed!';
    notifyListeners();

    Timer(const Duration(milliseconds: 300), () async {
      _stepCooldown = false;
      challengeHoldProgress = 0.0;
      remainingHoldSeconds = 2.0;

      if (currentChallengeIndex < challenges.length - 1) {
        currentChallengeIndex++;
        detectionStatus = currentChallenge?.instruction ?? 'Next challenge...';
        notifyListeners();
      } else {
        isDetecting = false;
        _faceLostTimer?.cancel();
        _faceLostTimer = null;
        detectionStatus = '✓ All steps completed! Capturing photo...';
        notifyListeners();

        await _stopStream();
        await snapAndSubmit();
      }
    });
  }

  Future<void> _stopStream() async {
    if (_isStreaming && cameraController != null) {
      try {
        await cameraController!.stopImageStream();
      } catch (_) {}
      _isStreaming = false;
    }
  }

  /// Create Real Backend Session
  Future<void> createSession() async {
    errorMessage = null;
    _countdownTimer?.cancel();
    _faceLostTimer?.cancel();
    _faceLostTimer = null;
    _challengeScores.clear();
    _computedLivenessScore = 0.0;

    try {
      registrationSession = await _service.createSession();
      remainingSeconds = registrationSession!.expiresInSeconds;
      currentChallengeIndex = 0;
      _startTimer();
      notifyListeners();
    } catch (e) {
      errorMessage = e.toString();
      notifyListeners();
      rethrow;
    }
  }

  void _startTimer() {
    _countdownTimer?.cancel();
    _countdownTimer = Timer.periodic(const Duration(seconds: 1), (timer) {
      if (remainingSeconds > 0) {
        remainingSeconds--;
        notifyListeners();
      } else {
        timer.cancel();
        errorMessage = 'Registration session expired. Please reopen.';
        notifyListeners();
      }
    });
  }

  /// Complete Face Registration: Snap from Camera & Submit to Backend
  Future<bool> snapAndSubmit() async {
    if (sessionId == null) {
      errorMessage = 'No active face registration session found.';
      notifyListeners();
      return false;
    }

    isSubmitting = true;
    errorMessage = null;
    notifyListeners();

    try {
      await _stopStream();

      if (cameraController == null || !cameraController!.value.isInitialized) {
        errorMessage =
            'Camera is not available. Please restart the app and try again.';
        isSubmitting = false;
        notifyListeners();
        return false;
      }

      try {
        final xfile = await cameraController!.takePicture();
        capturedImageBytes = await xfile.readAsBytes();
      } catch (e) {
        errorMessage = 'Failed to capture photo from camera: $e';
        isSubmitting = false;
        notifyListeners();
        return false;
      }

      if (capturedImageBytes == null || capturedImageBytes!.isEmpty) {
        errorMessage = 'Captured photo is empty. Please try again.';
        isSubmitting = false;
        notifyListeners();
        return false;
      }

      // Compute liveness score from all completed ML Kit challenge results
      _computedLivenessScore = _calculateLivenessScore(_challengeScores);

      verifyResult = await _service.verifyAndRegister(
        sessionId: sessionId!,
        imageBytes: capturedImageBytes!,
        filename: 'registered_face.jpg',
        livenessScore: _computedLivenessScore,
      );

      _countdownTimer?.cancel();
      isSuccess = true;
      isSubmitting = false;
      notifyListeners();
      return true;
    } catch (e) {
      errorMessage = e.toString();
      isSubmitting = false;
      notifyListeners();
      return false;
    }
  }

  /// One-Click Test Registration for Web (using embedded sample face)
  Future<bool> testSubmitWithSampleFace() async {
    if (sessionId == null) {
      try {
        await createSession();
      } catch (e) {
        errorMessage = 'Failed to create registration session: $e';
        notifyListeners();
        return false;
      }
    }

    isSubmitting = true;
    errorMessage = null;
    notifyListeners();

    try {
      final sampleBytes = await TestFaceHelper.getSampleFaceBytes();
      capturedImageBytes = sampleBytes;

      verifyResult = await _service.verifyAndRegister(
        sessionId: sessionId!,
        imageBytes: sampleBytes,
        filename: 'sample_face.jpg',
      );

      _countdownTimer?.cancel();
      isSuccess = true;
      isSubmitting = false;
      notifyListeners();
      return true;
    } catch (e) {
      errorMessage = e.toString();
      isSubmitting = false;
      notifyListeners();
      return false;
    }
  }

  @override
  void dispose() {
    _countdownTimer?.cancel();
    _faceLostTimer?.cancel();
    if (sessionId != null && !isSuccess) {
      _service.cancelSession(sessionId!);
    }
    _stopStream();
    _faceDetectionService.dispose();
    cameraController?.dispose();
    super.dispose();
  }
}
