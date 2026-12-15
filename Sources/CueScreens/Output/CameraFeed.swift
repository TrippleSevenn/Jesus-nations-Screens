import AVFoundation
import AppKit
import CoreVideo
import SwiftUI

/// Live video in: a camera or capture card (Blackmagic
/// UltraStudio, Elgato, a webcam, Desk View) on the media layer, under the
/// slides, like any background. One capture session at a time; screens
/// show it through preview layers and the Blackmagic outputs take its frames.
final class CameraFeed: NSObject, @unchecked Sendable, AVCaptureVideoDataOutputSampleBufferDelegate {
    static let shared = CameraFeed()

    let session = AVCaptureSession()
    private let queue = DispatchQueue(label: "cuescreens.camera")
    private let lock = NSLock()
    private var last: CVPixelBuffer?
    private(set) var deviceID: String?

    /// Cameras and capture devices on this Mac.
    static func devices() -> [AVCaptureDevice] {
        AVCaptureDevice.DiscoverySession(deviceTypes: [.builtInWideAngleCamera, .external, .continuityCamera, .deskViewCamera],
                                         mediaType: .video, position: .unspecified).devices
    }

    static func ref(for d: AVCaptureDevice) -> MediaRef {
        MediaRef(path: "camera:" + d.uniqueID, kind: .camera, loop: true, muted: true)
    }

    static func name(of m: MediaRef) -> String {
        let id = m.path.hasPrefix("camera:") ? String(m.path.dropFirst(7)) : m.path
        return devices().first { $0.uniqueID == id }?.localizedName ?? "Video input"
    }

    /// Starts capture from the device a media ref names. Asks for camera
    /// access the first time.
    @MainActor
    func start(_ m: MediaRef) {
        let id = m.path.hasPrefix("camera:") ? String(m.path.dropFirst(7)) : m.path
        guard id != deviceID || !session.isRunning else { return }
        // The screens engine has the camera: a capture card may take only one app.
        guard !ScreensEngineLink.outputsElsewhere else { return }
        AVCaptureDevice.requestAccess(for: .video) { ok in
            guard ok else {
                Task { @MainActor in Live.shared.log("Camera access is off. Turn it on in System Settings, Privacy and Security, Camera.") }
                return
            }
            self.queue.async { self.configure(id) }
        }
    }

    func stop() {
        queue.async {
            if self.session.isRunning { self.session.stopRunning() }
            self.lock.lock(); self.last = nil; self.lock.unlock()
            self.deviceID = nil
        }
    }

    private func configure(_ id: String) {
        guard let device = Self.devices().first(where: { $0.uniqueID == id }) ?? AVCaptureDevice(uniqueID: id),
              let input = try? AVCaptureDeviceInput(device: device) else {
            Task { @MainActor in Live.shared.log("That video input isn't connected.") }
            return
        }
        session.beginConfiguration()
        for i in session.inputs { session.removeInput(i) }
        for o in session.outputs { session.removeOutput(o) }
        // The quality is chosen for the new camera, after it's attached. Chosen while the old one was still in the
        // session, 1080p could be kept for a camera that can't send it (most built-in FaceTime cameras), and the
        // session then refused the new camera and ran empty. `.high` is what every camera can send.
        session.sessionPreset = .high
        guard session.canAddInput(input) else {
            session.commitConfiguration()
            if session.isRunning { session.stopRunning() }
            deviceID = nil
            let name = device.localizedName
            Task { @MainActor in Live.shared.log("Couldn't start \(name). Another app may be using it; close that app and choose it again.") }
            return
        }
        session.addInput(input)
        if session.canSetSessionPreset(.hd1920x1080) { session.sessionPreset = .hd1920x1080 }
        let out = AVCaptureVideoDataOutput()
        out.videoSettings = [kCVPixelBufferPixelFormatTypeKey as String: kCVPixelFormatType_32BGRA]
        out.alwaysDiscardsLateVideoFrames = true
        out.setSampleBufferDelegate(self, queue: queue)
        if session.canAddOutput(out) { session.addOutput(out) }
        session.commitConfiguration()
        deviceID = id
        if !session.isRunning { session.startRunning() }
    }

    /// The camera the session is showing now, by device id; nil when none is attached. For the self-tests.
    var attachedDeviceID: String? {
        queue.sync { (session.inputs.first as? AVCaptureDeviceInput)?.device.uniqueID }
    }

    func captureOutput(_ output: AVCaptureOutput, didOutput sampleBuffer: CMSampleBuffer, from connection: AVCaptureConnection) {
        guard let pb = CMSampleBufferGetImageBuffer(sampleBuffer) else { return }
        lock.lock(); last = pb; lock.unlock()
    }

    /// The newest frame, for the Blackmagic outputs.
    func frame() -> CVPixelBuffer? {
        lock.lock(); defer { lock.unlock() }
        return last
    }
}

/// The camera on a screen: a preview layer on the shared session, filling
/// the canvas.
struct CameraLayerView: NSViewRepresentable {
    func makeNSView(context: Context) -> NSView {
        let v = NSView()
        v.wantsLayer = true
        let layer = AVCaptureVideoPreviewLayer(session: CameraFeed.shared.session)
        layer.videoGravity = .resizeAspectFill
        layer.frame = v.bounds
        layer.autoresizingMask = [.layerWidthSizable, .layerHeightSizable]
        v.layer?.addSublayer(layer)
        return v
    }
    func updateNSView(_ nsView: NSView, context: Context) {}
}
