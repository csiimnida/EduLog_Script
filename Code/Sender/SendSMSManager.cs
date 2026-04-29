using CSILib.SoundManager.RunTime;
using UnityEngine;

namespace Code.Sender
{
    public class SendSMSManager : MonoBehaviour
    {
        private AndroidJavaObject currentActivity;
        private string phone = "000";
        private string text = "Test";
        
        // SMS 전송 결과 저장
        private bool _lastSendSuccess = false;

        // ? Awake 추가 (싱글톤 초기화 보장)
        private void Awake()
        {
            Debug.Log("[SendSMSManager] 초기화 완료");
        }

        /// <summary>
        /// SMS 전송 (성공 여부 반환)
        /// </summary>
        public bool SMSSent(string num, string msg)
        {
            if (string.IsNullOrWhiteSpace(num))
            {
                Debug.LogError("[SendSMSManager] SMSSent: 전화번호가 비어있습니다.");
                return false;
            }
            
            if (string.IsNullOrWhiteSpace(msg))
            {
                Debug.LogWarning("[SendSMSManager] SMSSent: 메시지가 비어있습니다. 빈 텍스트로 진행합니다.");
            }

            // 전화번호 정리: 공백과 하이픈 제거
            phone = num.Replace(" ", string.Empty).Replace("-", string.Empty);
            text = msg;
            
            Debug.Log($"[SendSMSManager] SMS 전송 시작 - 대상: {phone}, 메시지 길이: {text?.Length ?? 0}");
            
            // 전송 시도
            return Send();
        }

        /// <summary>
        /// SMS 전송 실행 (성공 여부 반환)
        /// </summary>
        private bool Send()
        {
            if (Application.platform == RuntimePlatform.Android)
            {
                try
                {
                    RunAndroidUiThread();
                    
                    // Android에서는 비동기이므로 결과를 정확히 알 수 없음
                    // 예외가 없으면 성공으로 간주
                    Debug.Log($"[SendSMSManager] Android SMS 전송 요청 완료 - {phone}");
                    return true;
                }
                catch (System.Exception ex)
                {
                    Debug.LogError($"[SendSMSManager] SMS 전송 실패: {ex.Message}\n{ex.StackTrace}");
                    return false;
                }
            }
            else
            {
                // 에디터나 다른 플랫폼
                Debug.LogWarning($"[SendSMSManager] Android가 아닙니다 (platform={Application.platform}). " +
                                $"SMS 전송 시뮬레이션 - 대상: {phone}, 메시지: {text}");
                
#if UNITY_EDITOR
                // 에디터에서는 성공으로 간주 (테스트용)
                return true;
#else
                return false;
#endif
            }
        }

        private void RunAndroidUiThread()
        {
            try
            {
                Debug.Log("[SendSMSManager] Android UI 스레드 접근 중...");
                
                AndroidJavaClass UnityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                currentActivity = UnityPlayer.GetStatic<AndroidJavaObject>("currentActivity");
                
                if (currentActivity == null)
                {
                    Debug.LogError("[SendSMSManager] currentActivity가 null입니다. UI 스레드에 접근할 수 없습니다.");
                    throw new System.Exception("currentActivity is null");
                }
                
                currentActivity.Call("runOnUiThread", new AndroidJavaRunnable(SendProcess));
                Debug.Log("[SendSMSManager] UI 스레드 작업 요청 완료");
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[SendSMSManager] RunAndroidUiThread 오류: {ex.Message}\n{ex.StackTrace}");
                throw; // 상위로 예외 전파
            }
        }

        private void SendProcess()
        {
            Debug.Log("[SendSMSManager] UI 스레드에서 실행 중");
            
            string alert;

            try
            {
                // Context 가져오기
                AndroidJavaObject context = currentActivity.Call<AndroidJavaObject>("getApplicationContext");
                
                if (context == null)
                {
                    Debug.LogError("[SendSMSManager] Context가 null입니다.");
                    alert = "오류: Context를 가져올 수 없습니다.";
                    ShowToast(context, alert);
                    return;
                }

                // SMS Manager로 전송
                AndroidJavaClass SMSManagerClass = new AndroidJavaClass("android.telephony.SmsManager");
                AndroidJavaObject SMSManagerObject = SMSManagerClass.CallStatic<AndroidJavaObject>("getDefault");
                
                if (SMSManagerObject == null)
                {
                    Debug.LogError("[SendSMSManager] SMS Manager를 가져올 수 없습니다.");
                    alert = "오류: SMS Manager를 초기화할 수 없습니다.";
                    ShowToast(context, alert);
                    return;
                }
                
                SMSManagerObject.Call("sendTextMessage", phone, null, text, null, null);

                alert = $"메시지 전송 성공: {phone}";
                Debug.Log($"[SendSMSManager] ? SMS 전송 성공 - {phone}");
                _lastSendSuccess = true;
            }
            catch (System.Exception e)
            {
                Debug.LogError($"[SendSMSManager] ? SMS 전송 오류: {e.Message}\n{e.StackTrace}");
                alert = "오류: 메시지 전송 실패";
                _lastSendSuccess = false;
            }

            // Toast 표시
            ShowToast(currentActivity?.Call<AndroidJavaObject>("getApplicationContext"), alert);
        }

        /// <summary>
        /// Android Toast 표시 (별도 메서드로 분리)
        /// </summary>
        private void ShowToast(AndroidJavaObject context, string message)
        {
            try
            {
                if (context == null)
                {
                    Debug.LogWarning($"[SendSMSManager] Context가 null이어서 Toast를 표시할 수 없습니다. 메시지: {message}");
                    return;
                }

                AndroidJavaClass Toast = new AndroidJavaClass("android.widget.Toast");
                AndroidJavaObject javaString = new AndroidJavaObject("java.lang.String", message);
                AndroidJavaObject toast = Toast.CallStatic<AndroidJavaObject>("makeText", 
                    context, javaString, Toast.GetStatic<int>("LENGTH_SHORT"));
                toast.Call("show");
                
                Debug.Log($"[SendSMSManager] Toast 표시: {message}");
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[SendSMSManager] Toast 표시 실패: {ex.Message}");
            }
        }

        private void OnDestroy()
        {
            Debug.Log("[SendSMSManager] 파괴됨");
        }
    }
}