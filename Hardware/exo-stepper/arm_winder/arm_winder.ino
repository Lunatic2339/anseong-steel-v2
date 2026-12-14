// 팔 줄 감기 장치 펌웨어  (N17 + L298N + AS5600 + ESP32, 한 대가 팔 하나, 2026-12-14)
// 보드: ESP32 DevKitC 30핀 / Arduino IDE 의 "ESP32 Dev Module" (arduino-cli: esp32:esp32:esp32)
// 명령 규약: ../규약.md  (게임과 PC 조종 창 pc_control\wind_control.bat 이 같은 규약을 쓴다)
// 배선: ../배선표.csv
//   IN1 D25, IN2 D26, IN3 D27, IN4 D14 / AS5600 SDA D21, SCL D22, VCC 3V3
//   ENA D32, ENB D33 (점퍼로 두어도 돈다. 그러면 팔을 펼 때의 브레이크 세기(drag)를 못 바꾸고 늘 100%)
//
// 구성: 손에 든 컨트롤러 → 어깨 → 등의 스풀(지름 8cm)로 줄이 감긴다. 모터 힘은 스풀 8cm 기준 약 5N.
//
// 하는 일
//   보정 C,1 / C,2 : 팔을 편 자세(1)와 가드 자세(2)에서, 줄을 조금 풀었다가 감아 팽팽해지는 각도를 잰다.
//                    게임이 그때의 어깨-손 거리(mm)를 같이 주면 "팔 거리 ↔ 감긴 각도"를 잇는다. 전원을 끄면 사라진다.
//   자동 A,1       : 줄을 팽팽하게 따라간다.
//                    팔을 펴면 모터를 돌리지 않고(역방향으로 버티지 않고) 전기 브레이크로 끌리게 풀어 준다: 당기는 맛, 드드득 없음.
//                    팔을 굽히면 감는다. 게임이 팔 거리와 속도(L)를 보내면 굽히기 시작하자마자, 늘어진 만큼 빠르게 감고
//                    팽팽해질 자리 조금 앞에서 보통 속도로 낮춰 엔코더로 멈춘다. 편 끝 근처에서는 최대 힘으로 붙잡는다.
//                    게임 거리는 몸을 돌리면 몇 cm 틀리므로, 줄이 팽팽하다고 엔코더로 확인될 때마다 그 차이를 배워 고친다.
//   붙잡기 R       : 그 자리에서 정해진 힘(최대 255)과 시간만큼 붙잡는다. 밀려서 모터가 미끄러지기 직전이면
//                    전류를 끄고 남은 시간은 브레이크로 버틴다(드드득 방지).
//   당기기 J       : 몸 쪽으로 정해진 길이만큼 빠르게 감고, 남은 시간은 붙잡는다. 가드 보정 자리를 넘지 않는다.
//   안전           : 연결 신호 H 가 0.3초 끊기면 다 끄고 풀어 준다. 엔코더·자석이 안 잡혀도 끈다.
//                    붙잡기·당기기는 최근 10초 동안 쓴 시간의 합을 제한한다(발열 한도는 아직 재지 않았다).
//
// 올릴 때는 12V 어댑터를 뽑아 두세요. 꽂는 순서는 USB 먼저, 어댑터 나중.

#include <Arduino.h>
#include <Wire.h>
#include <Preferences.h>
#include <math.h>

// ===== 바꿔도 되는 값 (T,이름,값 으로 바로 바꿀 수 있음. 전원을 끄면 아래 값으로 돌아감) =====
const float SPOOL_DIAM_CM   = 8.0;    // 스풀 지름(cm)
float windRpm               = 80.0;   // [rpm]    감는 속도(자동의 늘어진 줄 감기, 보정, 수동)
int   tensionPct            = 60;     // [force]  보통 힘(%): 감기, 팽팽하게 붙잡기
int   endPct                = 100;    // [endpct] 편 끝 근처에서 붙잡는 힘(%)
float endZoneDeg            = 20.0;   // [end]    펼침 각도 + 이만큼 안쪽부터 편 끝 힘 (20도 ≈ 1.4cm)
float stallDeg              = 1.3;    // [stall]  최근 4스텝 동안 엔코더가 명령보다 이만큼 덜 돌면 "팽팽해짐"
float pullDetectDeg         = 1.0;    // [pull]   붙잡고 있는데 풀리는 쪽으로 이만큼 밀리면 "팔을 펴는 중"
float slackDetectDeg        = 0.3;    // [slack]  붙잡고 있는데 감기는 쪽으로 이만큼 움직이면 "줄이 늘어짐"
unsigned long probeMs       = 300;    // [probe]  팽팽한지 한 스텝 살짝 감아 보는 간격(ms)
unsigned long freeStillMs   = 100;    // [still]  풀어 준 뒤 줄이 이만큼(ms) 안 움직이면 다시 감기 시작
float leadMmps              = 120.0;  // [lead]   게임이 보낸 팔 속도가 이보다 빠르면 미리 풀고(펼 때) 감는다(굽힐 때). 0 = 안 씀
float slipDeg               = 1.5;    // [slip]   붙잡기·당기기 중 모터가 명령보다 이만큼 밀리면 미끄러지기 직전 → 브레이크로 바꿈
                                      //          0 이면 밀려도 끝까지 전류로 버팀(미끄러지며 드드득 날 수 있음)
unsigned long heatBudgetMs  = 4000;   // [heat]   최근 10초 동안 붙잡기·당기기에 쓸 수 있는 시간의 합(ms)
unsigned long endTireMs     = 3000;   // [endms]  편 끝 힘을 이보다 오래 계속 쓰면 보통 힘으로 낮춘다(ms)
float fastRpm               = 150.0;  // [fastrpm] 당기기, 그리고 게임 거리로 본 늘어진 줄을 빠르게 감는 속도
float fastRampRpmPerS       = 1500.0; // [fastramp] 빠르게 감을 때 1초에 올리는 속도
int   dragPct               = 100;    // [drag]   팔을 펴서 풀어 줄 때 전기 브레이크 세기(%). ENA·ENB 가 D32·D33 이어야 조절됨
float marginMm              = 20.0;   // [margin] 게임 거리로 빠르게 감다가, 팽팽해질 자리 이만큼(mm) 앞에서 보통 속도로 낮춤
int   windDir               = -1;     // 모터 기준 "감기" 방향(-1 또는 1). 반대로 감기면 D

// ===== 고정 값 =====
const float START_RPM             = 30.0;    // 감기 시작 속도(여기서 목표 속도까지 가속)
const float RAMP_RPM_PER_S        = 300.0;   // 1초에 올리는 속도
const float RAMP_DOWN_RPM_PER_S   = 2000.0;  // 1초에 내리는 속도
const float PULL_START_RPM        = 60.0;    // 당기기·빠른 감기 시작 속도
const float BIAS_LIMIT_MM         = 120.0;   // 게임 거리 어긋남을 배울 때의 한도
const float CAL_RPM               = 20.0;    // 보정 마지막에 천천히 감는 속도
const int   CAL_BACKOFF_STEPS     = 24;      // 보정 시작 때 먼저 풀어 주는 양(반스텝 24 = 21.6도 ≈ 1.5cm)
const int   CAL_SETTLE_STEPS      = 8;       // 빠르게 감아 팽팽해진 뒤 다시 풀어 주는 양(7.2도 ≈ 0.5cm)
const long  CAL_MAX_STEPS         = 2000;    // 보정 때 5바퀴를 감아도 안 팽팽해지면 중단
const unsigned long KEY_TIMEOUT_MS  = 250;   // 수동 W/U 신호가 끊기면 멈춤
const unsigned long MANUAL_RETRY_MS = 300;   // 수동 감기가 팽팽해서 멈춘 뒤, 누르고 있으면 다시 감아 보는 간격
const unsigned long LINK_TIMEOUT_MS = 300;   // 연결 신호 H 가 끊기면 다 끄고 풀어 줌
const unsigned long ARM_STALE_MS    = 150;   // 게임 팔 거리 L 이 이보다 오래되면 쓰지 않음
const unsigned long STATUS_MS       = 100;   // S 줄(그리고 자세한 출력의 [상태]·#C) 간격
const unsigned long DATA_MS         = 20;    // 자세한 출력의 #D 간격 (초당 50번)
const unsigned long MAX_ACT_MS      = 500;   // 붙잡기·당기기 한 번의 최대 시간
const unsigned long MIN_ACT_MS      = 20;    // 이보다 짧게 남으면 하지 않음
const unsigned long HEAT_WINDOW_MS  = 10000; // 발열 한도를 보는 구간
const float MIN_RPM = 5.0, MAX_RPM = 150.0;

// ===== 핀 (배선표와 같음) =====
const int PIN_ENA = 32, PIN_ENB = 33;
const int IN_PINS[4] = {25, 26, 27, 14};     // IN1, IN2, IN3, IN4
const int PIN_SDA = 21, PIN_SCL = 22;
const uint8_t AS5600_ADDR = 0x36;
const int PWM_HZ = 20000, PWM_BITS = 8;

// 반스텝 순서 (IN1, IN2, IN3, IN4)
const uint8_t SEQ[8][4] = {
  {1, 0, 1, 0}, {0, 0, 1, 0}, {0, 1, 1, 0}, {0, 1, 0, 0},
  {0, 1, 0, 1}, {0, 0, 0, 1}, {1, 0, 0, 1}, {1, 0, 0, 0},
};
const long STEPS_PER_REV = 400;                                  // 반스텝 기준 1바퀴
const float DEG_PER_STEP = 360.0f / STEPS_PER_REV;               // 0.9도
const float CM_PER_DEG   = 3.14159265f * SPOOL_DIAM_CM / 360.0f; // 스풀 1도 = 줄 몇 cm
const float MM_PER_REV   = 3.14159265f * SPOOL_DIAM_CM * 10.0f;  // 스풀 1바퀴 = 줄 몇 mm
const float SPOOL_DEG_PER_MM = 1.0f / (CM_PER_DEG * 10.0f);      // 줄 1mm = 스풀 몇 도

enum Mode { M_IDLE, M_MANUAL, M_CAL_BACKOFF, M_CAL_FAST, M_CAL_SETTLE, M_CAL_WIND,
            M_AUTO_HOLD, M_AUTO_PROBE, M_AUTO_FREE, M_AUTO_WIND, M_GRIP, M_PULL };
Mode mode = M_IDLE;
bool autoOn = false;                // 자동 따라가기. 붙잡기·당기기가 끝나면 여기로 돌아감

// 오류 번호 (S 줄, E 줄)
enum ErrCode { E_NONE = 0, E_ENCODER = 1, E_MAGNET = 2, E_LINK = 3, E_CAL = 4, E_HEAT = 5 };
int lastErr = E_NONE;

// 모터
int phase = 0;
bool energized = false;
bool endHold = false;               // 편 끝 구간에서 편 끝 힘으로 붙잡는 중
bool endTired = false;              // 편 끝 힘을 오래 써서 보통 힘으로 낮춤
unsigned long endSinceMs = 0;
int dutyNow = 0;
long s = 0;                         // 감기 쪽으로 센 명령 스텝(반스텝)
float cmdOffset = 0;                // 명령 각도를 엔코더 각도에 맞추는 값
float curRpm = 0;
unsigned long nextStepUs = 0, lastRampMs = 0;
long sFree = 0; float wFree = 0; bool freeSyncValid = false;

// 엔코더
float encCum = 0, encLastDeg = 0;
bool encHave = false, encOk = false;
uint8_t encStatus = 0;
int encSign = 0;                    // 감긴 각도 W = encSign * encCum. 0 = 아직 모름

// 보정
bool hasExt = false, hasGuard = false;
float wExt = 0, wGuard = 0;
float extMm = NAN, guardMm = NAN;   // 보정 때 게임이 준 어깨-손 거리
int calWhich = 0;                   // 1 = 펼침, 2 = 가드
float calMm = NAN;
long calSteps = 0;
float calEncStart = 0;

// 수동
int manualDir = 0;                  // +1 감기, -1 풀기
bool manualStalled = false;
bool stallNotified = false, guardNotified = false;
unsigned long stallMs = 0;
long manStartS = 0;
float manStartEnc = 0;
unsigned long lastKeyMs = 0;

// 자동
float holdRefW = 0, probeW = 0, lastMoveW = 0;
unsigned long lastProbeMs = 0, stateMs = 0, lastMoveMs = 0;

// 게임이 보낸 팔 거리·속도 (L)
float armMm = 0, armRate = 0;
unsigned long armMs = 0;
bool armHave = false;
float biasDeg = 0;                  // 게임 거리로 본 "팽팽해질 각도" - 엔코더로 확인한 실제 각도 (배워서 고침)
int brakeNow = 0;                   // 지금 EN 을 켜 둔 비율(전류를 끈 동안의 브레이크 세기)

// 붙잡기·당기기
unsigned long actStartMs = 0, actUntilMs = 0;
float pullLimitW = 0;
bool actPrevEnergized = false;
bool gripBraking = false;           // 붙잡기가 밀려서 브레이크로 바뀜

// 발열 한도: 최근 붙잡기·당기기의 시작 시각과 길이
const int HEAT_N = 64;
unsigned long heatAt[HEAT_N], heatLen[HEAT_N];
int heatHead = 0, heatIdx = -1;

// 연결, 출력
unsigned long lastLinkMs = 0;
unsigned long lastEncUs = 0, lastStatus = 0, lastData = 0;
bool verbose = false;               // V,1: 그림·기록용 자세한 출력
char armId = '?';
Preferences prefs;
String rx;

// 팽팽함 감지: 최근 4스텝의 명령 각도와 엔코더 각도
const int HK = 4;
float histCmd[HK + 1], histEnc[HK + 1];
int histN = 0;

// ========== L298N ==========
void pwmSetup() {
  for (int i = 0; i < 4; i++) {
#if ESP_ARDUINO_VERSION_MAJOR >= 3
    ledcAttach(IN_PINS[i], PWM_HZ, PWM_BITS);
#else
    ledcSetup(i, PWM_HZ, PWM_BITS);
    ledcAttachPin(IN_PINS[i], i);
#endif
  }
#if ESP_ARDUINO_VERSION_MAJOR >= 3
  ledcAttach(PIN_ENA, PWM_HZ, PWM_BITS);
  ledcAttach(PIN_ENB, PWM_HZ, PWM_BITS);
#else
  ledcSetup(4, PWM_HZ, PWM_BITS);
  ledcAttachPin(PIN_ENA, 4);
  ledcAttachPin(PIN_ENB, 4);
#endif
}
void inWrite(int i, int duty) {
#if ESP_ARDUINO_VERSION_MAJOR >= 3
  ledcWrite(IN_PINS[i], duty);
#else
  ledcWrite(i, duty);
#endif
}
// EN(다리 켜기) 비율. 전류를 흘릴 때는 100, 끈 동안은 브레이크 세기
void enWrite(int pct) {
  int d = constrain(pct, 0, 100) * 255 / 100;
#if ESP_ARDUINO_VERSION_MAJOR >= 3
  ledcWrite(PIN_ENA, d);
  ledcWrite(PIN_ENB, d);
#else
  ledcWrite(4, d);
#endif
}

float W() { return encSign == 0 ? encCum : encSign * encCum; }   // 감긴 각도(엔코더 기준, 도)
float cmdW() { return s * DEG_PER_STEP + cmdOffset; }            // 감긴 각도(명령 기준, 엔코더에 맞춘 값)

void writePhase() {
  int d = dutyNow * 255 / 100;
  for (int i = 0; i < 4; i++) inWrite(i, SEQ[phase][i] ? d : 0);
  enWrite(100);
  energized = true;
  brakeNow = 0;
}

// 전류 끔(IN 을 모두 0). 모터를 어느 쪽으로도 돌리지 않는다.
// brakePct = EN 을 켜 두는 비율: 0 이면 코일이 떠서 그냥 풀리고, 높을수록 코일 양 끝이 묶여
// 돌리는 빠르기에 비례해 끌린다(전기 브레이크. 미끄러짐이 없어 드드득도 없다). ENA·ENB 를 점퍼로 두면 늘 100.
// 이때 위치를 기억해 두었다가 다시 켤 때 맞춤
void releaseMotor(int brakePct) {
  for (int i = 0; i < 4; i++) inWrite(i, 0);
  enWrite(brakePct);
  if (energized) { sFree = s; wFree = W(); freeSyncValid = (encSign != 0 && encOk); }
  energized = false;
  endHold = false;
  endTired = false;
  brakeNow = brakePct;
}
void freeMotor() { releaseMotor(0); }

// 전류 켬. 풀어 둔 사이 줄에 끌려 돈 만큼 엔코더로 상(phase)을 맞춘 뒤 켜서 덜컥거림을 줄임
void energize(int pct) {
  if (!energized) {
    if (freeSyncValid && encSign != 0) {
      long ds = lroundf((W() - wFree) / DEG_PER_STEP);
      s = sFree + ds;
      phase = (int)((((long)phase + (long)windDir * ds) % 8 + 8) % 8);
    }
    cmdOffset = W() - s * DEG_PER_STEP;
  }
  dutyNow = pct;
  writePhase();
}
void setDuty(int pct) { if (dutyNow != pct) { dutyNow = pct; if (energized) writePhase(); } }

// dirW: +1 = 감기, -1 = 풀기
void windStep(int dirW) {
  int motorDir = windDir * dirW;
  phase = (phase + (motorDir > 0 ? 1 : 7)) & 7;
  s += dirW;
  writePhase();
}

unsigned long stepIntervalUs(float rpm) { return (unsigned long)(60.0e6f / (rpm * STEPS_PER_REV)); }
bool stepDue() { return (long)(micros() - nextStepUs) >= 0; }
void scheduleNext(float rpm) {
  unsigned long iv = stepIntervalUs(rpm);
  nextStepUs += iv;                                   // 조금 늦어져도 평균 속도 유지
  if ((long)(micros() - nextStepUs) > (long)iv) nextStepUs = micros() + iv;  // 많이 밀리면 다시 맞춤
}
void rampToward(float target, float rampUpPerS) {
  unsigned long nowMs = millis();
  float dt = (nowMs - lastRampMs) / 1000.0f;
  lastRampMs = nowMs;
  if (curRpm < target) curRpm = min(target, curRpm + rampUpPerS * dt);
  else if (curRpm > target) curRpm = max(target, curRpm - RAMP_DOWN_RPM_PER_S * dt);
}

// ========== AS5600 ==========
bool readReg(uint8_t reg, uint8_t n, uint8_t *buf) {
  for (int k = 0; k < 3; k++) {
    Wire.beginTransmission(AS5600_ADDR);
    Wire.write(reg);
    if (Wire.endTransmission(false) != 0) continue;
    if (Wire.requestFrom((int)AS5600_ADDR, (int)n) != n) continue;
    for (uint8_t i = 0; i < n; i++) buf[i] = Wire.read();
    return true;
  }
  return false;
}
float wrap180(float d) { while (d > 180) d -= 360; while (d < -180) d += 360; return d; }

// 각도를 읽어 여러 바퀴를 이어 센 encCum 갱신. 한 번 실패해도 다음 읽기에서 이어서 셈
bool readEncoder() {
  uint8_t b[2];
  if (!readReg(0x0C, 2, b)) { encOk = false; return false; }   // 0x0C, 0x0D = RAW ANGLE
  float deg = (((uint16_t)(b[0] & 0x0F) << 8) | b[1]) * 360.0f / 4096.0f;
  if (encHave) encCum += wrap180(deg - encLastDeg);
  encLastDeg = deg; encHave = true; encOk = true;
  return true;
}
bool readMagnet() { uint8_t st; if (readReg(0x0B, 1, &st)) { encStatus = st; return true; } return false; }
bool magnetOk() { return encOk && (encStatus & 0x20) && !(encStatus & 0x18); }

// 엔코더 반응 속도 높이기: 저속 필터 16x → 4x (전원 끄면 원래대로 돌아가는 설정)
void configEncoderFilter() {
  uint8_t hi;
  if (!readReg(0x07, 1, &hi)) return;
  hi = (hi & ~0x1F) | 0x02;                           // FTH = 0, SF = 10(4x)
  Wire.beginTransmission(AS5600_ADDR);
  Wire.write(0x07); Wire.write(hi);
  Wire.endTransmission();
}

// ========== 팽팽함 감지 ==========
void histReset() { histN = 0; }
// 감기 스텝을 내기 "직전"마다 호출. 최근 최대 4스텝 동안 명령보다 엔코더가 stallDeg 넘게 덜 돌았으면 true.
bool histPushStall() {
  for (int i = 0; i < HK; i++) { histCmd[i] = histCmd[i + 1]; histEnc[i] = histEnc[i + 1]; }
  histCmd[HK] = s * DEG_PER_STEP;
  histEnc[HK] = W();
  if (histN < HK + 1) histN++;
  if (histN < 2) return false;
  int oldest = HK + 1 - histN;
  return (histCmd[HK] - histCmd[oldest]) - (histEnc[HK] - histEnc[oldest]) > stallDeg;
}

// ========== 팔 거리 ==========
// 게임이 보낸 팔 거리를 지금 써도 되나 (lead = 0 이면 게임 거리를 아예 안 씀)
bool armFresh() { return leadMmps > 0 && armHave && millis() - armMs <= ARM_STALE_MS; }
// 게임이 보낸 팔 속도(mm/s, +면 펴는 중). 못 쓰면 0
float lead() { return armFresh() ? armRate : 0.0f; }
bool leadExtending() { return leadMmps > 0 && lead() > leadMmps; }
bool leadBending()   { return leadMmps > 0 && lead() < -leadMmps; }

// 두 보정에 게임 거리가 있으면 "팔 거리 ↔ 감긴 각도"를 직선으로 잇는다
bool mapValid() {
  return hasExt && hasGuard && !isnan(extMm) && !isnan(guardMm) && fabsf(extMm - guardMm) >= 20.0f && fabsf(wGuard - wExt) >= 1.0f;
}
float degPerMm() { return (wGuard - wExt) / (guardMm - extMm); }  // 보통 음수: 팔이 길어지면 감긴 각도가 줄어듦
int armMmByEncoder() {
  if (!mapValid() || encSign == 0 || !encOk) return -1;
  return (int)lroundf(extMm + (W() - wExt) / degPerMm());
}
// 게임 거리로 본 "줄이 팽팽해질 각도"(배운 어긋남을 뺀 값)
float wTautByGame() { return wExt + (armMm - extMm) * degPerMm() - biasDeg; }
// 게임 거리로 본 남은 늘어짐(도, +면 늘어져 있음). 게임 거리를 못 쓰면 NAN
float slackByGame() {
  if (!mapValid() || !armFresh()) return NAN;
  return wTautByGame() - W();
}
bool gameSaysSlack(float mm) { float sl = slackByGame(); return !isnan(sl) && sl > mm * SPOOL_DEG_PER_MM; }
// 줄이 팽팽하다고 엔코더로 확인된 순간: 게임 거리와 실제의 차이를 조금씩 배운다
void learnBias() {
  if (!mapValid() || !armFresh()) return;
  float seen = (wExt + (armMm - extMm) * degPerMm()) - W();
  biasDeg += 0.3f * (seen - biasDeg);
  float lim = BIAS_LIMIT_MM * SPOOL_DEG_PER_MM;
  biasDeg = constrain(biasDeg, -lim, lim);
}

// ========== 발열 한도 ==========
unsigned long heatAllow(unsigned long ms) {
  unsigned long now = millis(), used = 0;
  for (int i = 0; i < HEAT_N; i++) if (heatLen[i] > 0 && now - heatAt[i] < HEAT_WINDOW_MS) used += heatLen[i];
  unsigned long left = used >= heatBudgetMs ? 0 : heatBudgetMs - used;
  return min(ms, left);
}
void heatCharge(unsigned long ms) {
  heatIdx = heatHead;
  heatAt[heatHead] = millis(); heatLen[heatHead] = ms;
  heatHead = (heatHead + 1) % HEAT_N;
}
// 일찍 끝나면 실제로 쓴 시간만 남긴다
void heatSettle() {
  if (heatIdx < 0) return;
  unsigned long used = millis() - actStartMs;
  if (used < heatLen[heatIdx]) heatLen[heatIdx] = used;
  heatIdx = -1;
}

// ========== 공통 ==========
bool isAutoMode() { return mode == M_AUTO_HOLD || mode == M_AUTO_PROBE || mode == M_AUTO_FREE || mode == M_AUTO_WIND; }
bool isCalMode() { return mode == M_CAL_BACKOFF || mode == M_CAL_FAST || mode == M_CAL_SETTLE || mode == M_CAL_WIND; }
bool isActMode() { return mode == M_GRIP || mode == M_PULL; }
bool atGuard() { return hasGuard && encSign != 0 && W() >= wGuard; }
bool linkAlive() { return millis() - lastLinkMs <= LINK_TIMEOUT_MS; }
int strengthToDuty(float strength) { return max(10, (int)lroundf(constrain(strength, 0.0f, 255.0f) * 100.0f / 255.0f)); }

// 자세한 출력일 때만 보내는 설명 줄 (자동 중 자주 생기는 일)
void note(const char *msg) { if (verbose) Serial.printf("--- %s\n", msg); }

// 다 끄고 풀어 줌. err = 왜 껐는지(시켜서 끄면 E_NONE)
void stopAll(const char *msg, int err) {
  if (err != E_NONE) lastErr = err;
  if (isActMode()) heatSettle();
  bool wasAuto = autoOn;
  mode = M_IDLE; autoOn = false; curRpm = 0; manualDir = 0;
  freeMotor();
  Serial.printf("--- %s\n", msg);
  if (wasAuto) Serial.printf("E,AUTO,0,%d\n", err);
}

void printHelp() {
  Serial.println("--- 명령(한 줄에 하나): H 연결 신호 | C,1[,mm] 펼침 보정 | C,2[,mm] 가드 보정 | A[,1/0] 자동 | L,mm,mm/s 팔 거리 | "
                 "R,세기,ms 붙잡기 | J,세기,mm,ms 당기기 | N 붙잡기·당기기 끝 | X 다 끄기 | I[,L/R] 맡은 팔 | "
                 "V[,1/0] 자세한 출력 | W/U 수동 감기/풀기 | F/S 속도 | +/- 힘 | D 방향 바꾸기 | T,이름,값 설정 | Q 설정 보기 | ? 도움말");
  Serial.println("--- H 가 0.3초 끊기면 다 끄고 풀어 줍니다. Arduino 시리얼 모니터보다 pc_control\\wind_control.bat 을 쓰세요.");
}

void printParams() {
  Serial.printf("#P rpm=%.0f force=%d endpct=%d end=%.1f stall=%.2f pull=%.2f slack=%.2f probe=%lu still=%lu "
                "lead=%.0f slip=%.1f heat=%lu endms=%lu fastrpm=%.0f fastramp=%.0f drag=%d margin=%.0f spool=%.1f\n",
                windRpm, tensionPct, endPct, endZoneDeg, stallDeg, pullDetectDeg, slackDetectDeg, probeMs, freeStillMs,
                leadMmps, slipDeg, heatBudgetMs, endTireMs, fastRpm, fastRampRpmPerS, dragPct, marginMm, SPOOL_DIAM_CM);
}

void applyParam(String name, String valStr) {
  name.trim(); name.toLowerCase(); valStr.trim();
  if (name.length() == 0 || valStr.length() == 0) { Serial.println("--- 설정 형식: T,이름,값"); return; }
  float v = valStr.toFloat();
  if (name == "rpm")          windRpm = constrain(v, MIN_RPM, MAX_RPM);
  else if (name == "force")   { tensionPct = constrain((int)lroundf(v), 10, 100); if (energized && !endHold && !isActMode()) setDuty(tensionPct); }
  else if (name == "endpct")  { endPct = constrain((int)lroundf(v), 10, 100); if (endHold && !endTired) setDuty(endPct); }
  else if (name == "end")     endZoneDeg = constrain(v, 0.0f, 90.0f);
  else if (name == "stall")   stallDeg = constrain(v, 0.5f, 3.0f);
  else if (name == "pull")    pullDetectDeg = constrain(v, 0.3f, 5.0f);
  else if (name == "slack")   slackDetectDeg = constrain(v, 0.1f, 2.0f);
  else if (name == "probe")   probeMs = (unsigned long)constrain(v, 50.0f, 2000.0f);
  else if (name == "still")   freeStillMs = (unsigned long)constrain(v, 30.0f, 1000.0f);
  else if (name == "lead")    leadMmps = constrain(v, 0.0f, 2000.0f);
  else if (name == "slip")    slipDeg = constrain(v, 0.0f, 10.0f);
  else if (name == "heat")    heatBudgetMs = (unsigned long)constrain(v, 0.0f, 10000.0f);
  else if (name == "endms")   endTireMs = (unsigned long)constrain(v, 100.0f, 60000.0f);
  else if (name == "fastrpm") fastRpm = constrain(v, MIN_RPM, MAX_RPM);
  else if (name == "fastramp") fastRampRpmPerS = constrain(v, 100.0f, 5000.0f);
  else if (name == "drag")    { dragPct = constrain((int)lroundf(v), 0, 100); if (mode == M_AUTO_FREE || (mode == M_GRIP && gripBraking)) enWrite(dragPct); }
  else if (name == "margin")  marginMm = constrain(v, 0.0f, 200.0f);
  else { Serial.printf("--- 모르는 설정: %s\n", name.c_str()); return; }
  Serial.printf("--- 설정 바꿈: %s = %s\n", name.c_str(), valStr.c_str());
  printParams();
}

// 편 끝 구간에 들어가고 나올 때의 힘. 오래 머물면 보통 힘으로 낮춤
void updateEnd(bool inEnd) {
  if (inEnd && !endHold) { endHold = true; endTired = false; endSinceMs = millis(); setDuty(endPct); }
  else if (!inEnd && endHold) { endHold = false; endTired = false; setDuty(tensionPct); }
  else if (inEnd && !endTired && millis() - endSinceMs > endTireMs) {
    endTired = true; setDuty(tensionPct);
    Serial.println("--- 편 끝에서 오래 붙잡아서 보통 힘으로 낮춤(발열)");
  }
}

// ========== 수동 ==========
void endManual() {
  long ds = s - manStartS;
  float dEnc = encCum - manStartEnc;
  // 엔코더 방향을 아직 모르면 이번에 자유롭게 움직인 결과로 알아냄
  if (encSign == 0 && encOk && labs(ds) >= 12 && fabsf(dEnc) >= 0.5f * labs(ds) * DEG_PER_STEP) {
    encSign = ((dEnc > 0) == (ds > 0)) ? 1 : -1;
    cmdOffset = W() - s * DEG_PER_STEP;
    Serial.println("--- 엔코더 방향 확인됨");
  }
  Serial.printf("--- 수동 %s 멈춤: 명령 %+.1f도", manualDir > 0 ? "감기" : "풀기", ds * DEG_PER_STEP);
  if (encSign != 0 && encOk) Serial.printf(" / 엔코더 %+.1f도\n", encSign * dEnc);
  else Serial.println();
  mode = M_IDLE; curRpm = 0; manualDir = 0;
}

void requestManual(int dir) {
  lastKeyMs = millis();
  if (mode == M_MANUAL && manualDir == dir) return;
  if (mode == M_MANUAL) endManual();
  if (mode != M_IDLE || autoOn) return;               // 보정·자동·붙잡기 중에는 무시
  energize(tensionPct);
  readEncoder();
  manualDir = dir; manualStalled = false; stallNotified = false; guardNotified = false; histReset();
  manStartS = s; manStartEnc = encCum;
  curRpm = min(windRpm, START_RPM); lastRampMs = millis(); nextStepUs = micros();
  mode = M_MANUAL;
  Serial.printf("--- 수동 %s 시작\n", dir > 0 ? "감기" : "풀기");
}

// ========== 보정 ==========
void calFail(const char *msg, int err) {
  int which = calWhich;
  stopAll(msg, err);
  Serial.printf("E,CAL,%d,0,%d\n", which, err);
}

void startCal(int which, float mm) {
  if (mode == M_MANUAL) endManual();
  if (isActMode()) heatSettle();
  if (autoOn) Serial.println("E,AUTO,0,0");
  autoOn = false; mode = M_IDLE; curRpm = 0;
  calWhich = which;
  readEncoder(); readMagnet();
  if (!magnetOk()) {
    lastErr = E_MAGNET;
    freeMotor();
    Serial.println("--- 보정 못 함: 자석이 감지되지 않음 (자석 위치 확인)");
    Serial.printf("E,CAL,%d,0,%d\n", which, E_MAGNET);
    return;
  }
  lastErr = E_NONE;
  calMm = mm;
  energize(tensionPct);
  endHold = false;
  delay(100);
  readEncoder();
  calEncStart = encCum; calSteps = 0;
  nextStepUs = micros();
  mode = M_CAL_BACKOFF;
  if (isnan(mm)) Serial.printf("--- %s 보정 시작: 자세를 그대로 유지하세요\n", which == 1 ? "펼침" : "가드");
  else Serial.printf("--- %s 보정 시작(팔 거리 %.0fmm): 자세를 그대로 유지하세요\n", which == 1 ? "펼침" : "가드", mm);
}

void calDone() {
  windStep(-1);                                       // 미끄러지기 전에 한 스텝 되돌림
  delay(50);
  readEncoder();
  float w = W();
  if (calWhich == 1) { wExt = w; hasExt = true; extMm = calMm; }
  else { wGuard = w; hasGuard = true; guardMm = calMm; }
  biasDeg = 0;
  mode = M_IDLE;                                      // 그 자리에서 붙잡고 있음
  Serial.printf("--- %s 보정 완료: %+.1f도\n", calWhich == 1 ? "펼침" : "가드", w);
  Serial.printf("E,CAL,%d,1,%.1f\n", calWhich, w);
  if (hasExt && hasGuard) {
    float range = wGuard - wExt;
    Serial.printf("--- 범위 %.1f도 (줄 %.1fcm)%s\n", range, range * CM_PER_DEG,
                  range < 30 ? "  ※ 너무 작음: 펼침은 쭉 편 자세, 가드는 굽힌 자세로 다시 보정" : "");
    if (mapValid()) {
      float ratio = degPerMm() / -SPOOL_DEG_PER_MM;
      Serial.printf("--- 팔 거리 %.0f→%.0fmm 에 줄 %.1fcm: 스풀로 잰 것의 %.2f배%s\n", extMm, guardMm, range * CM_PER_DEG, ratio,
                    (ratio < 0.6f || ratio > 1.6f) ? "  ※ 많이 다름: 줄이 걸렸거나 조끼가 헐렁하거나 어깨 짐작이 틀림" : "");
      Serial.printf("E,MAP,%.2f\n", ratio);
    }
  }
}

// ========== 자동 ==========
void toAutoHold(float ref) { holdRefW = ref; lastProbeMs = millis(); mode = M_AUTO_HOLD; }
void toAutoWind() {
  energize(tensionPct);
  setDuty(tensionPct);
  endHold = false; endTired = false;
  histReset();
  curRpm = START_RPM; lastRampMs = millis(); nextStepUs = micros();
  mode = M_AUTO_WIND;
}
void toAutoFree() {
  releaseMotor(dragPct);
  lastMoveW = W(); lastMoveMs = millis();
  mode = M_AUTO_FREE;
}
void enterEndHold(float w) {
  energize(endPct);
  endHold = true; endTired = false; endSinceMs = millis();
  toAutoHold(w);
}

void startAuto() {
  if (mode == M_MANUAL) endManual();
  if (autoOn) return;
  int err = E_NONE;
  const char *why = nullptr;
  if (isCalMode()) why = "보정 중이라 자동을 켤 수 없어요";
  else if (!hasExt || !hasGuard) { why = "자동 못 켬: 1(펼침), 2(가드) 보정을 먼저 하세요"; err = E_CAL; }
  else if (wGuard - wExt < 30) { why = "자동 못 켬: 보정 범위가 너무 작아요 (다시 보정)"; err = E_CAL; }
  else {
    readEncoder(); readMagnet();
    if (!magnetOk()) { why = "자동 못 켬: 자석이 감지되지 않음"; err = E_MAGNET; }
  }
  if (why) {
    Serial.printf("--- %s\n", why);
    Serial.printf("E,AUTO,0,%d\n", err);
    return;
  }
  if (isActMode()) heatSettle();
  lastErr = E_NONE;
  autoOn = true;
  float w = W();
  if (w <= wExt + endZoneDeg) enterEndHold(w);
  else { energize(tensionPct); endHold = false; toAutoHold(w); }
  Serial.println("--- 자동 시작 (A 또는 X 로 끄기)");
  Serial.println("E,AUTO,1");
}

void stopAuto() {
  if (!autoOn) return;
  autoOn = false;
  if (isAutoMode()) {
    mode = M_IDLE; curRpm = 0;
    if (energized) setDuty(tensionPct);
    endHold = false; endTired = false;
  }
  Serial.println("--- 자동 끔 (그 자리에서 붙잡음, 전류를 끄려면 X)");
  Serial.println("E,AUTO,0,0");
}

// ========== 붙잡기·당기기 ==========
void endAct();

bool canAct(const char *what) {
  if (mode == M_MANUAL || isCalMode()) { Serial.printf("--- %s 무시: 보정·수동 중\n", what); return false; }
  if (encSign == 0 || !magnetOk()) { Serial.printf("--- %s 무시: 보정 전이거나 자석이 안 잡힘\n", what); return false; }
  return true;
}

void startAct(bool pull, float strength, float mm, float msF) {
  const char *what = pull ? "당기기" : "붙잡기";
  if (!canAct(what)) return;
  if (isActMode()) heatSettle();                      // 이어서 오면 앞의 것은 여기서 끝
  else actPrevEnergized = energized;
  unsigned long ms = (unsigned long)constrain(msF, 0.0f, (float)MAX_ACT_MS);
  unsigned long allowed = heatAllow(ms);
  if (allowed < MIN_ACT_MS) {
    lastErr = E_HEAT;
    Serial.printf("--- %s 안 함: 발열 한도(최근 10초 %lums)\n", what, heatBudgetMs);
    Serial.println("E,HEAT");
    if (isActMode()) endAct();
    return;
  }
  if (allowed < ms) Serial.printf("--- %s 줄임: 발열 한도라 %lums → %lums\n", what, ms, allowed);
  if (lastErr == E_HEAT) lastErr = E_NONE;
  heatCharge(allowed);
  actStartMs = millis(); actUntilMs = actStartMs + allowed;
  readEncoder();
  energize(strengthToDuty(strength));
  endHold = false; endTired = false;
  gripBraking = false;
  if (pull && mm > 0) {
    pullLimitW = W() + mm * SPOOL_DEG_PER_MM;
    if (hasGuard) pullLimitW = min(pullLimitW, wGuard);
    if (pullLimitW > W() + DEG_PER_STEP) {
      histReset();
      curRpm = PULL_START_RPM; lastRampMs = millis(); nextStepUs = micros();
      mode = M_PULL;
      return;
    }
  }
  mode = M_GRIP;
}

// 밀려서 모터가 미끄러지기 직전: 전류를 끄고 남은 시간은 브레이크로 버팀(드드득 없이)
void gripToBrake() {
  releaseMotor(dragPct);
  gripBraking = true;
  mode = M_GRIP;
  Serial.println("E,SLIP");
  note("밀려서 전류 대신 브레이크로 버팀");
}

// 붙잡기·당기기를 끝내고 하던 것으로
void endAct() {
  heatSettle();
  bool braking = gripBraking;
  gripBraking = false;
  if (autoOn) {
    if (braking || !energized) toAutoFree();          // 팔이 밀고 있었음 → 브레이크로 끌리며 따라감
    else { setDuty(tensionPct); endHold = false; toAutoHold(W()); }
  } else {
    mode = M_IDLE; curRpm = 0;
    if (!braking && actPrevEnergized) setDuty(tensionPct); else freeMotor();
  }
}

// ========== 상태 출력 ==========
const char *stateName() {
  switch (mode) {
    case M_IDLE:        return energized ? "HOLD" : "OFF";
    case M_MANUAL:      return "MANUAL";
    case M_CAL_BACKOFF:
    case M_CAL_FAST:
    case M_CAL_SETTLE:
    case M_CAL_WIND:    return "CAL";
    case M_AUTO_HOLD:
    case M_AUTO_PROBE:  return endHold ? "END" : "FOLLOW";
    case M_AUTO_FREE:   return "FREE";
    case M_AUTO_WIND:   return "WIND";
    case M_GRIP:        return "GRIP";
    case M_PULL:        return "PULL";
  }
  return "OFF";
}
const char *modeTag() {
  switch (mode) {
    case M_IDLE:        return energized ? "[정지-붙잡음]" : "[정지-풀림]";
    case M_MANUAL:      return manualDir > 0 ? (manualStalled ? "[수동-팽팽해서 멈춤]" : "[수동-감는 중]") : "[수동-푸는 중]";
    case M_CAL_BACKOFF: return "[보정-줄 풀어 주는 중]";
    case M_CAL_FAST:    return "[보정-감는 중]";
    case M_CAL_SETTLE:  return "[보정-조금 풀어 주는 중]";
    case M_CAL_WIND:    return "[보정-천천히 감는 중]";
    case M_AUTO_HOLD:
    case M_AUTO_PROBE:  return endHold ? "[자동-끝에서 최대 힘]" : "[자동-팽팽 유지]";
    case M_AUTO_FREE:   return "[자동-풀어 줌]";
    case M_AUTO_WIND:   return "[자동-늘어진 줄 감기]";
    case M_GRIP:        return gripBraking ? "[붙잡기-밀려서 브레이크]" : "[붙잡기]";
    case M_PULL:        return "[당기기]";
  }
  return "[?]";
}
// 그림용 상태 코드: 0 정지-풀림, 1 정지-붙잡음, 2 수동 감기, 3 수동 풀기, 4 보정, 5 자동 붙잡음, 6 자동 끝 최대 힘,
//                   7 자동 풀어 줌, 8 자동 감기, 9 붙잡기, 10 당기기
int modeCode() {
  switch (mode) {
    case M_IDLE:        return energized ? 1 : 0;
    case M_MANUAL:      return manualDir > 0 ? 2 : 3;
    case M_CAL_BACKOFF:
    case M_CAL_FAST:
    case M_CAL_SETTLE:
    case M_CAL_WIND:    return 4;
    case M_AUTO_HOLD:
    case M_AUTO_PROBE:  return endHold ? 6 : 5;
    case M_AUTO_FREE:   return 7;
    case M_AUTO_WIND:   return 8;
    case M_GRIP:        return 9;
    case M_PULL:        return 10;
  }
  return 0;
}
int errNow() {
  if (!encOk) return E_ENCODER;
  if (!(encStatus & 0x20)) return E_MAGNET;
  return lastErr;
}

// 게임용 상태 줄 (항상, 0.1초마다)
void printS() {
  Serial.printf("S,%s,%d,%d,%d,%d,%d\n", stateName(), energized ? dutyNow : 0, errNow(), armMmByEncoder(),
                (hasExt ? 1 : 0) | (hasGuard ? 2 : 0), autoOn ? 1 : 0);
}

// 사람이 읽는 상태 줄과 보정값 (자세한 출력일 때 0.1초마다)
void printVerbose() {
  float w = W();
  float base = hasExt ? wExt : 0;
  String cal = String("펼침 ") + (hasExt ? String(wExt, 0) : String("--")) +
               " 가드 " + (hasGuard ? String(wGuard, 0) : String("--"));
  if (hasExt && hasGuard) cal += " (범위 " + String((wGuard - wExt) * CM_PER_DEG, 1) + "cm)";
  Serial.printf("%s %s %+6.1fcm (%+7.1f도) | %s | 속도 %3.0f RPM 힘 %d%% | 자석:%s%s%s\n",
                modeTag(), hasExt ? "펼침 기준" : "켠 뒤 기준", (w - base) * CM_PER_DEG, w - base,
                cal.c_str(), windRpm, tensionPct,
                !encOk ? "응답 없음" : (encStatus & 0x20) ? ((encStatus & 0x18) ? "감지(거리 조정 필요)" : "감지") : "없음",
                autoOn ? " | 자동" : "",
                encSign == 0 ? " | 엔코더 방향 모름(보정하면 알아냄)" : "");
  Serial.printf("#C ext=%.2f guard=%.2f he=%d hg=%d end=%.1f spool=%.1f sign=%d force=%d extmm=%.0f guardmm=%.0f arm=%c link=%d\n",
                wExt, wGuard, hasExt ? 1 : 0, hasGuard ? 1 : 0, endZoneDeg, SPOOL_DIAM_CM, encSign, tensionPct,
                isnan(extMm) ? -1.0f : extMm, isnan(guardMm) ? -1.0f : guardMm, armId, linkAlive() ? 1 : 0);
}

// 그림·기록용 빠른 데이터 (자세한 출력일 때 DATA_MS 마다). t = ESP32 가 켜진 뒤 ms
void printData() {
  float sl = slackByGame();
  Serial.printf("#D t=%lu w=%.2f cmd=%.2f mode=%d en=%d mag=%d rpm=%.1f duty=%d brake=%d arm=%d lead=%.0f slack=%.0f bias=%.0f\n",
                millis(), W(), cmdW(), modeCode(), energized ? 1 : 0, (encOk && (encStatus & 0x20)) ? 1 : 0, curRpm,
                energized ? dutyNow : 0, energized ? 0 : brakeNow, armMmByEncoder(), lead(),
                isnan(sl) ? -999.0f : sl / SPOOL_DEG_PER_MM, biasDeg / SPOOL_DEG_PER_MM);
}

// ========== 맡은 팔 ==========
void loadArmId() {
  prefs.begin("exo", true);
  armId = (char)prefs.getUChar("arm", '?');
  prefs.end();
  if (armId != 'L' && armId != 'R') armId = '?';
}
void saveArmId(char c) {
  prefs.begin("exo", false);
  prefs.putUChar("arm", (uint8_t)c);
  prefs.end();
  armId = c;
  Serial.printf("--- 맡은 팔 저장: %s\n", c == 'L' ? "왼팔" : "오른팔");
}

// ========== 명령 ==========
const int MAXTOK = 5;
String tok[MAXTOK];
int ntok = 0;
bool has(int i) { return i < ntok && tok[i].length() > 0; }
float num(int i) { return has(i) ? tok[i].toFloat() : NAN; }

void handleLine(String line) {
  line.trim();
  if (line.length() == 0) return;
  ntok = 0;
  int start = 0;
  for (int i = 0; i <= (int)line.length() && ntok < MAXTOK; i++) {
    if (i == (int)line.length() || line[i] == ',') { tok[ntok] = line.substring(start, i); tok[ntok].trim(); ntok++; start = i + 1; }
  }
  if (tok[0].length() != 1) { Serial.printf("--- 모르는 명령: %s\n", line.c_str()); return; }
  char c = toupper(tok[0][0]);
  switch (c) {
    case 'H': lastLinkMs = millis(); break;
    case 'C': {
      int which = (int)num(1);
      if (which != 1 && which != 2) { Serial.println("--- 보정 형식: C,1[,mm] 또는 C,2[,mm]"); break; }
      float mm = num(2);
      if (!isnan(mm) && (mm < 50 || mm > 1500)) mm = NAN;   // 말이 안 되는 거리는 버림
      startCal(which, mm);
      break;
    }
    case 'A':
      if (ntok < 2) { if (autoOn) stopAuto(); else startAuto(); }
      else if (num(1) != 0) startAuto();
      else stopAuto();
      break;
    case 'L':
      if (has(1)) { armMm = num(1); armRate = has(2) ? num(2) : 0; armMs = millis(); armHave = true; }
      break;
    case 'R':
      if (has(1) && has(2)) startAct(false, num(1), 0, num(2));
      else Serial.println("--- 붙잡기 형식: R,세기,ms");
      break;
    case 'J':
      if (has(1) && has(2) && has(3)) startAct(true, num(1), num(2), num(3));
      else Serial.println("--- 당기기 형식: J,세기,mm,ms");
      break;
    case 'N':
      if (isActMode()) endAct();
      break;
    case 'X':
      stopAll("멈춤 (전류 끔)", E_NONE);
      break;
    case 'I':
      if (has(1)) {
        char a = toupper(tok[1][0]);
        if (a == 'L' || a == 'R') saveArmId(a);
        else Serial.println("--- 맡은 팔 형식: I,L 또는 I,R");
      }
      Serial.printf("I,%c\n", armId);
      break;
    case 'V':
      verbose = (ntok < 2) ? !verbose : (num(1) != 0);
      if (verbose) printParams();
      break;
    case 'Q': printParams(); break;
    case 'T':
      if (ntok >= 3) applyParam(tok[1], tok[2]);
      else Serial.println("--- 설정 형식: T,이름,값");
      break;
    case 'W': lastLinkMs = millis(); if (!autoOn && !isActMode()) requestManual(+1); break;
    case 'U': lastLinkMs = millis(); if (!autoOn && !isActMode()) requestManual(-1); break;
    case 'F':
      windRpm = min(MAX_RPM, windRpm + 5.0f);
      Serial.printf("--- 감는 속도 %.0f RPM (줄 %.1f cm/초)\n", windRpm, windRpm / 60.0f * MM_PER_REV / 10.0f);
      printParams();
      break;
    case 'S':
      windRpm = max(MIN_RPM, windRpm - 5.0f);
      Serial.printf("--- 감는 속도 %.0f RPM (줄 %.1f cm/초)\n", windRpm, windRpm / 60.0f * MM_PER_REV / 10.0f);
      printParams();
      break;
    case '+': case '=':
      tensionPct = min(100, tensionPct + 10);
      if (energized && !endHold && !isActMode()) setDuty(tensionPct);
      Serial.printf("--- 힘 %d%%\n", tensionPct);
      printParams();
      break;
    case '-': case '_':
      tensionPct = max(10, tensionPct - 10);
      if (energized && !endHold && !isActMode()) setDuty(tensionPct);
      Serial.printf("--- 힘 %d%%\n", tensionPct);
      printParams();
      break;
    case 'D':
      stopAll("감기 방향 바꿈. 보정을 다시 하세요", E_NONE);
      windDir = -windDir;                             // 감기 방향이 바뀌면 "감긴 각도"의 부호도 바뀜
      s = -s; sFree = -sFree; wFree = -wFree; encSign = -encSign; cmdOffset = -cmdOffset;
      hasExt = hasGuard = false; extMm = guardMm = NAN;
      break;
    case '?':
      printHelp();
      break;
    default:
      Serial.printf("--- 모르는 명령: %s\n", line.c_str());
      break;
  }
}

void pollSerial() {
  while (Serial.available()) {
    char c = (char)Serial.read();
    if (c == '\n' || c == '\r') { if (rx.length() > 0) { handleLine(rx); rx = ""; } }
    else if (rx.length() < 64) rx += c;
  }
}

// ========== setup / loop ==========
void setup() {
  pinMode(PIN_ENA, OUTPUT); pinMode(PIN_ENB, OUTPUT);
  digitalWrite(PIN_ENA, LOW); digitalWrite(PIN_ENB, LOW);   // 가장 먼저 모터를 끔
  pwmSetup();
  for (int i = 0; i < 4; i++) inWrite(i, 0);
  enWrite(0);
  Serial.setTxBufferSize(4096);                       // 출력이 스텝 타이밍을 막지 않도록
  Serial.setRxBufferSize(1024);
  Serial.begin(115200);
  Wire.begin(PIN_SDA, PIN_SCL);
  Wire.setClock(100000);                              // 브레드보드 긴 선에서도 안정적인 100kHz
  Wire.setTimeOut(20);
  delay(300);
  configEncoderFilter();
  readEncoder(); readMagnet();
  loadArmId();
  for (int i = 0; i < HEAT_N; i++) { heatAt[i] = 0; heatLen[i] = 0; }
  rx.reserve(80);
  Serial.println();
  Serial.printf("--- 팔 줄 감기 장치: 스풀 %.0fcm, 맡은 팔 %s. 보정 C,1 / C,2 → 자동 A,1. 명령 규약은 규약.md\n",
                SPOOL_DIAM_CM, armId == 'L' ? "왼팔" : armId == 'R' ? "오른팔" : "모름(I,L 또는 I,R 로 저장)");
  Serial.printf("I,%c\n", armId);
}

void loop() {
  pollSerial();

  // 엔코더: 자동으로 붙잡거나 풀어 줄 때와 붙잡기 중에는 1ms마다, 그 외에는 5ms마다 (감을 때는 스텝마다 따로 읽음)
  unsigned long encEveryUs = (mode == M_AUTO_FREE || mode == M_AUTO_HOLD || mode == M_AUTO_PROBE || mode == M_GRIP) ? 1000 : 5000;
  if (micros() - lastEncUs >= encEveryUs) { lastEncUs = micros(); readEncoder(); }

  // 안전: 연결 신호가 끊기면 다 끔
  if ((energized || mode != M_IDLE || autoOn) && !linkAlive()) {
    stopAll("연결 신호(H)가 끊겨서 다 끄고 풀어 줌", E_LINK);
    Serial.printf("E,STOP,%d\n", E_LINK);
  }
  // 안전: 엔코더·자석을 못 믿으면 자동·보정·붙잡기를 끔
  if (autoOn || isCalMode() || isActMode()) {
    int err = !encOk ? E_ENCODER : !(encStatus & 0x20) ? E_MAGNET : E_NONE;
    if (err != E_NONE) {
      bool wasCal = isCalMode();
      int which = calWhich;
      stopAll(err == E_ENCODER ? "엔코더를 못 읽어서 다 끄고 풀어 줌" : "자석이 감지되지 않아서 다 끄고 풀어 줌 (자석 위치 확인)", err);
      Serial.printf("E,STOP,%d\n", err);
      if (wasCal) Serial.printf("E,CAL,%d,0,%d\n", which, err);
    }
  }

  switch (mode) {
    case M_IDLE:
      break;

    case M_MANUAL:
      // 수동은 보정과 상관없이 누르는 동안 움직임. 감을 때만 팽팽함을 확인해서 "드드득"을 막음
      if (millis() - lastKeyMs > KEY_TIMEOUT_MS) { endManual(); break; }
      rampToward(windRpm, RAMP_RPM_PER_S);
      if (stepDue()) {
        if (manualDir > 0 && encSign != 0) {
          if (manualStalled) {
            if (millis() - stallMs < MANUAL_RETRY_MS) { nextStepUs = micros() + 2000; break; }
            manualStalled = false; histReset(); curRpm = START_RPM;
          }
          readEncoder();
          if (histPushStall()) {
            windStep(-1);                             // 한 스텝 되돌려서 미끄러지기 전에 멈춤
            manualStalled = true; stallMs = millis(); histReset();
            if (!stallNotified) {
              Serial.println("--- 줄이 팽팽해서 잠깐 멈춤 (누르고 있으면 0.3초마다 다시 감아 봄)");
              stallNotified = true;
            }
            nextStepUs = micros() + 2000;
            break;
          }
          if (!guardNotified && atGuard()) {
            Serial.println("--- 가드 보정 위치보다 더 감는 중 (수동이라 계속 감음)");
            guardNotified = true;
          }
        }
        windStep(manualDir);
        scheduleNext(curRpm);
      }
      break;

    case M_CAL_BACKOFF:
      if (stepDue()) {
        if (calSteps < CAL_BACKOFF_STEPS) { windStep(-1); calSteps++; scheduleNext(CAL_RPM); }
        else {
          delay(100);
          readEncoder();
          float d = encCum - calEncStart;
          if (fabsf(d) < 0.5f * CAL_BACKOFF_STEPS * DEG_PER_STEP) {
            calFail("보정 실패: 모터를 돌렸는데 엔코더가 거의 안 움직임 (자석이 축에 고정됐는지 확인)", E_CAL);
            break;
          }
          int sign = (d < 0) ? 1 : -1;                // 풀었을 때 감긴 각도가 줄어들도록
          if (encSign != 0 && sign != encSign) {
            hasExt = hasGuard = false; extMm = guardMm = NAN;
            Serial.println("--- 엔코더 방향이 이전과 달라서 이전 보정을 지움");
          }
          encSign = sign;
          cmdOffset = W() - s * DEG_PER_STEP;
          histReset(); calSteps = 0;
          curRpm = START_RPM; lastRampMs = millis(); nextStepUs = micros();
          mode = M_CAL_FAST;
        }
      }
      break;

    case M_CAL_FAST:
      // 늘어진 줄을 빠르게 감아 일단 팽팽하게
      rampToward(windRpm, RAMP_RPM_PER_S);
      if (stepDue()) {
        if (calSteps >= CAL_MAX_STEPS) { calFail("보정 실패: 5바퀴를 감아도 줄이 팽팽해지지 않음", E_CAL); break; }
        readEncoder();
        if (!histPushStall()) { windStep(+1); calSteps++; scheduleNext(curRpm); }
        else {
          windStep(-1);
          calSteps = 0;
          nextStepUs = micros() + 50000;              // 잠깐 쉬었다가 조금 풀어 줌
          mode = M_CAL_SETTLE;
        }
      }
      break;

    case M_CAL_SETTLE:
      if (stepDue()) {
        if (calSteps < CAL_SETTLE_STEPS) { windStep(-1); calSteps++; scheduleNext(CAL_RPM); }
        else { histReset(); calSteps = 0; nextStepUs = micros() + 20000; mode = M_CAL_WIND; }
      }
      break;

    case M_CAL_WIND:
      // 천천히 감아 팽팽해지는 각도를 정확히 잼
      if (stepDue()) {
        if (calSteps >= CAL_MAX_STEPS) { calFail("보정 실패: 5바퀴를 감아도 줄이 팽팽해지지 않음", E_CAL); break; }
        readEncoder();
        if (!histPushStall()) { windStep(+1); calSteps++; scheduleNext(CAL_RPM); }
        else calDone();
      }
      break;

    case M_AUTO_HOLD: {
      float w = W();
      bool inEnd = (w <= wExt + endZoneDeg);
      updateEnd(inEnd);
      if (inEnd) holdRefW = min(holdRefW, w);          // 끝에서 밀려 미끄러져도 기준을 따라감
      if (!inEnd && (w < holdRefW - pullDetectDeg || leadExtending())) {
        toAutoFree();
        note(leadExtending() ? "팔 펴기 시작(게임) → 미리 풀어 줌" : "팔 펴는 중 → 풀어 줌");
      } else if (w < wGuard && (w > holdRefW + slackDetectDeg || leadBending() || gameSaysSlack(2 * marginMm))) {
        toAutoWind();
        note(leadBending() ? "팔 굽히기 시작(게임) → 미리 감기" : gameSaysSlack(2 * marginMm) ? "게임 거리로 보니 줄이 늘어짐 → 감기" : "줄 늘어짐 → 감기");
      } else if (!inEnd && millis() - lastProbeMs >= probeMs && w < wGuard - DEG_PER_STEP) {
        probeW = w; windStep(+1); stateMs = millis(); mode = M_AUTO_PROBE;   // 한 스텝 살짝 감아 봄
      }
      break;
    }

    case M_AUTO_PROBE:
      if (millis() - stateMs >= 25) {
        if (W() - probeW >= 0.5f * DEG_PER_STEP) { toAutoWind(); note("줄 늘어짐 → 감기"); }
        else { windStep(-1); learnBias(); toAutoHold(probeW); }   // 아직 팽팽함 → 되돌리고 계속 붙잡음
      }
      break;

    case M_AUTO_FREE: {
      float w = W();
      if (w <= wExt + endZoneDeg) {
        enterEndHold(w);
        note("편 끝 근처 → 최대 힘으로 붙잡음");
      } else if ((leadBending() || gameSaysSlack(2 * marginMm)) && w < wGuard) {
        toAutoWind();
        note(leadBending() ? "팔 굽히기 시작(게임) → 미리 감기" : "게임 거리로 보니 줄이 늘어짐 → 감기");
      } else if (fabsf(w - lastMoveW) > 0.3f) {
        lastMoveW = w; lastMoveMs = millis();
      } else if (!leadExtending() && millis() - lastMoveMs >= freeStillMs) {
        if (w < wGuard) { toAutoWind(); note("팔이 멈춤 → 다시 감기"); }   // 늘어졌으면 감기, 팽팽하면 곧 멈춤
        else { energize(tensionPct); toAutoHold(w); }
      }
      break;
    }

    case M_AUTO_WIND: {
      if (leadExtending()) { toAutoFree(); note("팔 펴기 시작(게임) → 감기 멈추고 풀어 줌"); break; }
      float target = windRpm;
      float ld = lead();
      if (ld < 0) target = max(target, min(MAX_RPM, -ld / MM_PER_REV * 60.0f * 1.15f));   // 굽히는 속도에 맞춰 감기
      bool fast = gameSaysSlack(marginMm);            // 게임 거리로 보아 아직 많이 늘어져 있음 → 빠르게
      if (fast) target = max(target, fastRpm);
      rampToward(target, fast ? fastRampRpmPerS : RAMP_RPM_PER_S);
      if (stepDue()) {
        readEncoder();
        if (W() >= wGuard) { toAutoHold(W()); note("가드 위치 → 더 안 감음"); break; }
        if (histPushStall()) {                        // 팽팽해짐(엔코더가 명령을 못 따라옴) → 더 감지 않음
          windStep(-1);                               // 미끄러지기 전에 한 스텝 되돌림
          readEncoder();
          learnBias();
          toAutoHold(W());
          note("팽팽해짐 → 멈춰서 붙잡음");
        } else { windStep(+1); scheduleNext(curRpm); }
      }
      break;
    }

    case M_GRIP:
      // 명령보다 실제가 풀리는 쪽으로 slip 넘게 밀림 = 곧 미끄러짐 → 브레이크로
      if (!gripBraking && slipDeg > 0 && cmdW() - W() > slipDeg) gripToBrake();
      if ((long)(millis() - actUntilMs) >= 0) endAct();
      break;

    case M_PULL:
      if ((long)(millis() - actUntilMs) >= 0) { endAct(); break; }
      if (slipDeg > 0 && cmdW() - W() > slipDeg + DEG_PER_STEP) { gripToBrake(); break; }
      rampToward(fastRpm, fastRampRpmPerS);
      if (stepDue()) {
        readEncoder();
        if (W() >= pullLimitW) { mode = M_GRIP; break; }
        if (histPushStall()) {                        // 사람이 버팀 → 거기서 붙잡음
          windStep(-1);
          mode = M_GRIP;
          break;
        }
        windStep(+1); scheduleNext(curRpm);
      }
      break;
  }

  unsigned long now = millis();
  if (now - lastStatus >= STATUS_MS) {
    lastStatus = now;
    readMagnet();
    printS();
    if (verbose) printVerbose();
  }
  if (verbose && now - lastData >= DATA_MS) { lastData = now; printData(); }
}
