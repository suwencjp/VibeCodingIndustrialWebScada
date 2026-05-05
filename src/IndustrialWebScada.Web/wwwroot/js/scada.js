// SCADA SignalR 辅助脚本
window.scadaHelper = {
    playAlarmSound: function () {
        try {
            var ctx = new (window.AudioContext || window.webkitAudioContext)();
            var osc = ctx.createOscillator();
            var gain = ctx.createGain();
            osc.connect(gain);
            gain.connect(ctx.destination);
            osc.frequency.value = 800;
            gain.gain.value = 0.3;
            osc.start();
            setTimeout(function () { osc.stop(); ctx.close(); }, 500);
        } catch (e) { }
    }
};