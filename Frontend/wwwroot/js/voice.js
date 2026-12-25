// Mock Interview Coach — browser voice helpers (Week 2).
//
// Record: MediaRecorder captures the mic; on stop we decode the audio,
// downsample to 16 kHz mono, and encode a WAV — the exact format
// Azure Speech short-audio REST wants. The WAV goes to the API as
// base64; the transcript comes back and is shown for editing before
// anything is scored. Audio is never stored.
//
// Play: the API returns MP3 bytes (base64) for the spoken question.

window.coachVoice = (() => {
    let mediaRecorder = null;
    let chunks = [];
    let stream = null;

    async function startRecording() {
        stream = await navigator.mediaDevices.getUserMedia({ audio: true });
        chunks = [];
        mediaRecorder = new MediaRecorder(stream);
        mediaRecorder.ondataavailable = e => { if (e.data.size > 0) chunks.push(e.data); };
        mediaRecorder.start();
        return true;
    }

    // Stops recording; resolves to base64 WAV (16 kHz mono PCM).
    function stopRecording() {
        return new Promise((resolve, reject) => {
            if (!mediaRecorder) { reject("Not recording."); return; }
            mediaRecorder.onstop = async () => {
                try {
                    const blob = new Blob(chunks, { type: mediaRecorder.mimeType });
                    if (stream) stream.getTracks().forEach(t => t.stop());
                    const arrayBuffer = await blob.arrayBuffer();
                    const audioCtx = new (window.AudioContext || window.webkitAudioContext)();
                    const decoded = await audioCtx.decodeAudioData(arrayBuffer);
                    const wav = encodeWav16kMono(decoded);
                    resolve(arrayBufferToBase64(wav));
                } catch (err) {
                    reject("Could not process the recording: " + err);
                }
            };
            mediaRecorder.stop();
        });
    }

    function encodeWav16kMono(audioBuffer) {
        const targetRate = 16000;
        const source = audioBuffer.getChannelData(0);
        const ratio = audioBuffer.sampleRate / targetRate;
        const length = Math.floor(source.length / ratio);
        const pcm = new Int16Array(length);
        for (let i = 0; i < length; i++) {
            const sample = source[Math.floor(i * ratio)];
            pcm[i] = Math.max(-32768, Math.min(32767, Math.round(sample * 32767)));
        }
        const buffer = new ArrayBuffer(44 + pcm.length * 2);
        const view = new DataView(buffer);
        const writeString = (offset, s) => { for (let i = 0; i < s.length; i++) view.setUint8(offset + i, s.charCodeAt(i)); };
        writeString(0, "RIFF");
        view.setUint32(4, 36 + pcm.length * 2, true);
        writeString(8, "WAVE");
        writeString(12, "fmt ");
        view.setUint32(16, 16, true);          // PCM chunk size
        view.setUint16(20, 1, true);           // PCM format
        view.setUint16(22, 1, true);           // mono
        view.setUint32(24, targetRate, true);  // sample rate
        view.setUint32(28, targetRate * 2, true); // byte rate
        view.setUint16(32, 2, true);           // block align
        view.setUint16(34, 16, true);          // bits per sample
        writeString(36, "data");
        view.setUint32(40, pcm.length * 2, true);
        pcm.forEach((s, i) => view.setInt16(44 + i * 2, s, true));
        return buffer;
    }

    function arrayBufferToBase64(buffer) {
        let binary = "";
        const bytes = new Uint8Array(buffer);
        const chunk = 0x8000;
        for (let i = 0; i < bytes.length; i += chunk) {
            binary += String.fromCharCode.apply(null, bytes.subarray(i, i + chunk));
        }
        return btoa(binary);
    }

    function playMp3Base64(base64) {
        const audio = new Audio("data:audio/mpeg;base64," + base64);
        return audio.play();
    }

    return { startRecording, stopRecording, playMp3Base64 };
})();
