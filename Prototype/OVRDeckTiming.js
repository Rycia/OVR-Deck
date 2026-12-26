// Mixxx controller script. Channel 14, CC 102-105 form one timing sample.
var OVRDeckTiming = {};
OVRDeckTiming.connections = [];
OVRDeckTiming.active = 0;
OVRDeckTiming.pick = function() {
    var a = engine.getValue("[Channel1]", "play");
    var b = engine.getValue("[Channel2]", "play");
    if (!a || !b) return a ? 1 : b ? 2 : 0;
    var x = engine.getValue("[Master]", "crossfader");
    var left = engine.getValue("[Channel1]", "volume") * Math.min(1, 1-x);
    var right = engine.getValue("[Channel2]", "volume") * Math.min(1, 1+x);
    if (Math.abs(left-right) < 0.03) return OVRDeckTiming.active || 1;
    return left > right ? 1 : 2;
};
OVRDeckTiming.update = function(value, group, key) {
    var deck = OVRDeckTiming.pick();
    if (!deck) {
        if (OVRDeckTiming.active) midi.sendShortMsg(0xBD,105,0);
        OVRDeckTiming.active = 0;
        return;
    }
    if (key !== "beat_active" || value !== 1 || group !== "[Channel"+deck+"]") return;
    var rate = Math.round(engine.getValue(group,"bpm")*100);
    if (!(rate >= 2000 && rate <= 50000)) return;
    OVRDeckTiming.active = deck;
    midi.sendShortMsg(0xBD,102,rate >> 14);
    midi.sendShortMsg(0xBD,103,(rate >> 7) & 127);
    midi.sendShortMsg(0xBD,104,rate & 127);
    midi.sendShortMsg(0xBD,105,deck);
};
OVRDeckTiming.init = function() {
    for (var i=1; i<=2; ++i) {
        var group = "[Channel"+i+"]";
        OVRDeckTiming.connections.push(engine.makeConnection(group,"beat_active",OVRDeckTiming.update));
        OVRDeckTiming.connections.push(engine.makeConnection(group,"play",OVRDeckTiming.update));
    }
};
OVRDeckTiming.shutdown = function() {
    OVRDeckTiming.connections.forEach(function(c){ c.disconnect(); });
    OVRDeckTiming.connections = [];
    OVRDeckTiming.active = 0;
    midi.sendShortMsg(0xBD,105,0);
};
