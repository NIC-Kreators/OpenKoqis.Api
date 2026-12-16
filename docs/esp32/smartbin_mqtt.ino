/*
  SmartBin MQTT — умный мусорный контейнер для OpenKoqis Demo
  ESP32 + HC-SR04 (ультразвук, заполненность) + MQ-2 (дым/газ)

  Подключается к Wi-Fi и публикует телеметрию по MQTT в топик:
    devices/smartbin-01/telemetry

  Также остаётся локальный веб-интерфейс по IP ESP32 (видно в Serial Monitor):
    /      — веб-страница с данными
    /data  — JSON с показаниями

  Библиотека (установить в Arduino IDE -> Library Manager):
    PubSubClient by Nick O'Leary

  Плата в Arduino IDE: "ESP32 Dev Module".
*/

#include <WiFi.h>
#include <WebServer.h>
#include <PubSubClient.h>

// ================== НАСТРОЙКИ ==================

// --- Wi-Fi (подключите ESP32 и ноутбук с сервером к одной сети / точке доступа телефона) ---
const char* WIFI_SSID = "YOUR_WIFI_SSID";
const char* WIFI_PASS = "YOUR_WIFI_PASSWORD";

// --- MQTT брокер (IP вашего ноутбука, на котором запущен Aspire / Mosquitto) ---
const char* MQTT_HOST   = "192.168.1.100";
const int   MQTT_PORT   = 1883;
const char* DEVICE_KEY  = "smartbin-01";                  // совпадает с POST /api/v1/demo/iitu
const char* MQTT_TOPIC  = "devices/smartbin-01/telemetry";

// --- Частота отправки телеметрии по MQTT ---
const unsigned long MQTT_PUBLISH_INTERVAL_MS = 2000;
const unsigned long MQTT_RECONNECT_INTERVAL_MS = 3000;

// --- Пины ---
const int PIN_TRIG     = 5;    // HC-SR04 Trig
const int PIN_ECHO     = 18;   // HC-SR04 Echo (через делитель напряжения!)
const int PIN_SMOKE_AO = 34;   // MQ-2 AO (через делитель напряжения!), только ADC1
const int PIN_LED      = 2;    // встроенный светодиод

// --- Контейнер (в сантиметрах) ---
const float BIN_EMPTY_CM = 36.3;
const float BIN_FULL_CM  = 5.0;

const int FILL_WARN_PCT = 70;  // "скоро заполнится"
const int FILL_FULL_PCT = 90;  // "требует вывоза"

// --- Датчик дыма MQ-2 ---
const unsigned long SMOKE_WARMUP_MS = 60000;
const int SMOKE_DELTA_WARN  = 120;
const int SMOKE_DELTA_ALARM = 250;
const int SMOKE_ABS_ALARM   = 1500;

// --- Частота опроса датчиков ---
const unsigned long SENSOR_INTERVAL_MS = 500;

// ================== СОСТОЯНИЕ ==================

WebServer server(80);
WiFiClient wifiClient;
PubSubClient mqtt(wifiClient);

float distanceCm   = -1;
int   fillPercent  = -1;
const char* fillState = "error";   // ok | warn | full | error

int   smokeRaw      = 0;
float smokeBaseline = -1;
const char* smokeState = "warmup"; // warmup | ok | warn | alarm

int lastPublishedFill = -999;
const char* lastPublishedSmokeState = "";
unsigned long lastMqttPublishMs = 0;
unsigned long lastMqttReconnectMs = 0;

// ================== ВЕБ-СТРАНИЦА ==================

const char INDEX_HTML[] PROGMEM = R"rawliteral(
<!DOCTYPE html>
<html lang="ru">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1">
<title>Smart Bin · OpenKoqis</title>
<style>
:root{--bg:#f4f5f7;--card:#fff;--txt:#1d1f23;--mut:#7a7f87;--ok:#2e9d5b;--warn:#e0a100;--bad:#d63c3c}
*{box-sizing:border-box}
body{margin:0;font-family:-apple-system,"Segoe UI",Roboto,sans-serif;background:var(--bg);color:var(--txt)}
.wrap{max-width:420px;margin:0 auto;padding:20px 16px}
h1{font-size:20px;margin:0 0 4px}
.sub{color:var(--mut);font-size:13px;margin-bottom:16px}
.card{background:var(--card);border-radius:14px;padding:16px;margin-bottom:12px;box-shadow:0 1px 3px rgba(0,0,0,.06)}
.lbl{font-size:12px;color:var(--mut);text-transform:uppercase;letter-spacing:.05em}
.big{font-size:44px;font-weight:700;margin:6px 0 10px}
.bar{height:14px;background:#e8eaed;border-radius:7px;overflow:hidden}
.fill{height:100%;width:0;background:var(--ok);transition:width .4s,background .4s}
.row{display:flex;justify-content:space-between;font-size:13px;color:var(--mut);margin-top:10px}
.badge{display:inline-block;padding:7px 14px;border-radius:999px;font-weight:600;font-size:15px;color:#fff;background:var(--mut);margin:10px 0 0}
.ok{background:var(--ok)}.warn{background:var(--warn)}.bad{background:var(--bad)}
.alarm{animation:bl 1s infinite}@keyframes bl{50%{opacity:.35}}
.foot{font-size:12px;color:var(--mut);text-align:center;margin-top:8px}
</style>
</head>
<body>
<div class="wrap">
  <h1>Умный контейнер</h1>
  <div class="sub">SmartBin-01 · OpenKoqis MQTT</div>

  <div class="card">
    <div class="lbl">Заполненность</div>
    <div class="big" id="fill">--%</div>
    <div class="bar"><div class="fill" id="bar"></div></div>
    <div class="row"><span id="fstate">—</span><span id="dist">— см</span></div>
  </div>

  <div class="card">
    <div class="lbl">Датчик дыма</div>
    <div class="badge" id="sbadge">—</div>
    <div class="row"><span id="sraw">Значение: —</span><span id="sbase">База: —</span></div>
  </div>

  <div class="foot" id="foot">Подключение…</div>
</div>

<script>
const $=id=>document.getElementById(id);
const FS={ok:'Норма',warn:'Скоро заполнится',full:'Требует вывоза',error:'Ошибка датчика'};
const FC={ok:'var(--ok)',warn:'var(--warn)',full:'var(--bad)',error:'var(--mut)'};
const SS={warmup:['Прогрев',''],ok:['Норма','ok'],warn:['Повышенный уровень','warn'],alarm:['ДЫМ / ВОЗГОРАНИЕ!','bad alarm']};
function fmt(s){const m=Math.floor(s/60);return m>0?m+' мин':s+' с';}
async function tick(){
  try{
    const r=await fetch('/data',{cache:'no-store'});
    const d=await r.json();
    if(d.fill<0){$('fill').textContent='--%';$('bar').style.width='0';}
    else{$('fill').textContent=d.fill+'%';$('bar').style.width=d.fill+'%';}
    $('bar').style.background=FC[d.fillState]||FC.error;
    $('fstate').textContent=FS[d.fillState]||FS.error;
    $('dist').textContent=d.distance<0?'— см':d.distance.toFixed(1)+' см';
    const s=SS[d.smokeState]||SS.warmup;
    $('sbadge').textContent=s[0]+(d.smokeState==='warmup'?' · '+d.warmupLeft+' с':'');
    $('sbadge').className='badge '+s[1];
    $('sraw').textContent='Значение: '+d.smoke;
    $('sbase').textContent='База: '+(d.baseline<0?'—':d.baseline);
    $('foot').textContent='MQTT: '+(d.mqtt?'подключён':'нет связи')+' · '+new Date().toLocaleTimeString()+' · '+fmt(d.uptime);
  }catch(e){
    $('foot').textContent='Нет связи с устройством';
  }
}
tick();
setInterval(tick,1000);
</script>
</body>
</html>
)rawliteral";

// ================== УЛЬТРАЗВУК ==================

float readDistanceOnce() {
  digitalWrite(PIN_TRIG, LOW);
  delayMicroseconds(2);
  digitalWrite(PIN_TRIG, HIGH);
  delayMicroseconds(10);
  digitalWrite(PIN_TRIG, LOW);

  unsigned long duration = pulseIn(PIN_ECHO, HIGH, 30000UL);
  if (duration == 0) return -1;
  return duration * 0.0343f / 2.0f;
}

float readDistanceMedian() {
  float v[5];
  int n = 0;
  for (int i = 0; i < 5; i++) {
    float d = readDistanceOnce();
    if (d > 0 && d < 400) v[n++] = d;
    delay(25);
  }
  if (n == 0) return -1;

  for (int i = 1; i < n; i++) {
    float key = v[i];
    int j = i - 1;
    while (j >= 0 && v[j] > key) { v[j + 1] = v[j]; j--; }
    v[j + 1] = key;
  }
  return v[n / 2];
}

void updateUltrasonic() {
  distanceCm = readDistanceMedian();

  if (distanceCm < 0) {
    fillPercent = -1;
    fillState = "error";
    return;
  }

  float pct = (BIN_EMPTY_CM - distanceCm) / (BIN_EMPTY_CM - BIN_FULL_CM) * 100.0f;
  fillPercent = constrain((int)lroundf(pct), 0, 100);

  if (fillPercent >= FILL_FULL_PCT)      fillState = "full";
  else if (fillPercent >= FILL_WARN_PCT) fillState = "warn";
  else                                   fillState = "ok";
}

// ================== ДАТЧИК ДЫМА ==================

int readSmokeAvg() {
  long sum = 0;
  for (int i = 0; i < 16; i++) {
    sum += analogRead(PIN_SMOKE_AO);
    delayMicroseconds(200);
  }
  return (int)(sum / 16);
}

void updateSmoke() {
  smokeRaw = readSmokeAvg();

  if (millis() < SMOKE_WARMUP_MS) {
    smokeState = "warmup";
    return;
  }

  if (smokeBaseline < 0) smokeBaseline = smokeRaw;

  int delta = smokeRaw - (int)smokeBaseline;

  if (delta >= SMOKE_DELTA_ALARM || smokeRaw >= SMOKE_ABS_ALARM) {
    smokeState = "alarm";
  } else if (delta >= SMOKE_DELTA_WARN) {
    smokeState = "warn";
  } else {
    smokeState = "ok";
    smokeBaseline = smokeBaseline * 0.995f + smokeRaw * 0.005f;
  }
}

// ================== СВЕТОДИОД ==================

void updateLed() {
  if (strcmp(smokeState, "alarm") == 0) {
    digitalWrite(PIN_LED, (millis() / 250) % 2);
  } else if (strcmp(fillState, "full") == 0) {
    digitalWrite(PIN_LED, HIGH);
  } else {
    digitalWrite(PIN_LED, LOW);
  }
}

// ================== JSON & MQTT ==================

void buildTelemetryJson(char* out, size_t outSize, bool includeMqttStatus) {
  unsigned long now = millis();
  unsigned long warmupLeft = now < SMOKE_WARMUP_MS ? (SMOKE_WARMUP_MS - now) / 1000 : 0;
  int baseline = smokeBaseline < 0 ? -1 : (int)lroundf(smokeBaseline);

  if (includeMqttStatus) {
    snprintf(out, outSize,
      "{\"fill\":%d,\"distance\":%.1f,\"fillState\":\"%s\","
      "\"smoke\":%d,\"baseline\":%d,\"smokeState\":\"%s\","
      "\"warmupLeft\":%lu,\"uptime\":%lu,\"mqtt\":%s}",
      fillPercent, distanceCm, fillState,
      smokeRaw, baseline, smokeState,
      warmupLeft, now / 1000, mqtt.connected() ? "true" : "false");
  } else {
    snprintf(out, outSize,
      "{\"fill\":%d,\"distance\":%.1f,\"fillState\":\"%s\","
      "\"smoke\":%d,\"baseline\":%d,\"smokeState\":\"%s\","
      "\"warmupLeft\":%lu,\"uptime\":%lu}",
      fillPercent, distanceCm, fillState,
      smokeRaw, baseline, smokeState,
      warmupLeft, now / 1000);
  }
}

void ensureMqttConnected() {
  if (WiFi.status() != WL_CONNECTED || mqtt.connected()) return;

  unsigned long now = millis();
  if (now - lastMqttReconnectMs < MQTT_RECONNECT_INTERVAL_MS) return;
  lastMqttReconnectMs = now;

  Serial.printf("MQTT connecting to %s:%d...\n", MQTT_HOST, MQTT_PORT);
  if (mqtt.connect(DEVICE_KEY)) {
    Serial.printf("MQTT connected! Publishing to %s\n", MQTT_TOPIC);
  } else {
    Serial.printf("MQTT connect failed, rc=%d\n", mqtt.state());
  }
}

void publishTelemetryIfNeeded() {
  if (!mqtt.connected()) return;

  unsigned long now = millis();
  bool smokeChanged = strcmp(smokeState, lastPublishedSmokeState) != 0;
  bool fillChanged  = abs(fillPercent - lastPublishedFill) >= 2;
  bool intervalDue  = (now - lastMqttPublishMs) >= MQTT_PUBLISH_INTERVAL_MS;

  if (!intervalDue && !smokeChanged && !fillChanged) return;

  char json[320];
  buildTelemetryJson(json, sizeof(json), false);

  if (mqtt.publish(MQTT_TOPIC, json)) {
    lastMqttPublishMs = now;
    lastPublishedFill = fillPercent;
    lastPublishedSmokeState = smokeState;
    Serial.printf("MQTT -> %s: %s\n", MQTT_TOPIC, json);
  } else {
    Serial.println("MQTT publish failed");
  }
}

// ================== ВЕБ-СЕРВЕР ==================

void handleRoot() {
  server.send_P(200, "text/html; charset=utf-8", INDEX_HTML);
}

void handleData() {
  char json[340];
  buildTelemetryJson(json, sizeof(json), true);

  server.sendHeader("Access-Control-Allow-Origin", "*");
  server.sendHeader("Cache-Control", "no-store");
  server.send(200, "application/json", json);
}

void handleNotFound() {
  server.sendHeader("Location", "/");
  server.send(302, "text/plain", "");
}

// ================== SETUP / LOOP ==================

void setup() {
  Serial.begin(115200);
  delay(200);
  Serial.println();
  Serial.println("=== SmartBin MQTT (OpenKoqis Demo) ===");

  pinMode(PIN_TRIG, OUTPUT);
  pinMode(PIN_ECHO, INPUT);
  pinMode(PIN_LED, OUTPUT);
  digitalWrite(PIN_TRIG, LOW);
  digitalWrite(PIN_LED, LOW);

  analogReadResolution(12);

  WiFi.mode(WIFI_STA);
  WiFi.setAutoReconnect(true);
  WiFi.begin(WIFI_SSID, WIFI_PASS);

  Serial.printf("Connecting to Wi-Fi '%s'", WIFI_SSID);
  unsigned long start = millis();
  while (WiFi.status() != WL_CONNECTED && millis() - start < 15000) {
    delay(300);
    Serial.print(".");
  }
  Serial.println();

  if (WiFi.status() == WL_CONNECTED) {
    Serial.print("Wi-Fi connected! Local IP: http://");
    Serial.println(WiFi.localIP());
  } else {
    Serial.println("Wi-Fi not yet connected, will keep retrying in background...");
  }

  mqtt.setServer(MQTT_HOST, MQTT_PORT);
  mqtt.setBufferSize(512);

  server.on("/", handleRoot);
  server.on("/data", handleData);
  server.onNotFound(handleNotFound);
  server.begin();
  Serial.println("Local web server started");
}

void loop() {
  server.handleClient();
  ensureMqttConnected();
  mqtt.loop();

  static unsigned long lastRead = 0;
  if (millis() - lastRead >= SENSOR_INTERVAL_MS) {
    lastRead = millis();
    updateUltrasonic();
    updateSmoke();
    publishTelemetryIfNeeded();

    Serial.printf("Dist: %.1f cm | Fill: %d%% (%s) | Smoke: %d, base %d (%s) | MQTT: %s\n",
                  distanceCm, fillPercent, fillState,
                  smokeRaw, smokeBaseline < 0 ? -1 : (int)smokeBaseline, smokeState,
                  mqtt.connected() ? "OK" : "OFF");
  }

  updateLed();
}
