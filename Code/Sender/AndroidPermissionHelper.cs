using System;
using Code.Android;
using Code.Login;
using Code.Manager;
using Code.PocketBase;
using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.Android;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Code.Sender
{
    public class AndroidPermissionHelper : MonoBehaviour
    {
        private const string Permission_Send_Sms = "android.permission.SEND_SMS";
        
        public bool isPermissionGranted { get; private set; } = false;
        
        [Header("UI References")]
        [SerializeField] private TextMeshProUGUI SSIDText;
        [SerializeField] private TextMeshProUGUI statusText;
        
        [Header("Events")]
        public UnityEvent<bool> OnDeConnectedWifi;
        
        private string _mySSAID;
        private bool _isInitializing = false;
        private UserAccountUI _userAccountUI; // ✅ UserAccountUI 참조 저장
        [SerializeField] private Button logOutBt; 

        private async void Start()
        {

            if (_isInitializing)
            {
                Debug.LogWarning("AndroidPermissionHelper: 이미 초기화 중입니다.");
                return;
            }

            // PocketBase 네트워크 상태 이벤트 구독
            if (DataManager.Instance != null && DataManager.Instance.pocketBaseManager != null)
            {
                DataManager.Instance.pocketBaseManager.OnNetworkStatusChanged += OnNetworkStatusChanged;
            }

            _isInitializing = true;

            try
            {
                // ✅ UserAccountUI 참조 가져오기
                _userAccountUI = GameObject.FindAnyObjectByType<UserAccountUI>();
                
                // 디바이스 고유 ID 가져오기
                _mySSAID = SsaidProvider.GetSsaid();
                
                if (SSIDText != null)
                {
                    SSIDText.SetText(_mySSAID);
                }

                Debug.Log($"[AndroidPermissionHelper] SSAID: {_mySSAID}");

                // 초기화 시작
                await InitializeApp();
            }
            catch (Exception ex)
            {
                Debug.LogError($"[AndroidPermissionHelper] 앱 초기화 중 오류: {ex.Message}\n{ex.StackTrace}");
                UpdateStatus("초기화 오류가 발생했습니다.");
                await UniTask.Delay(2000);
                QuitApp();
            }
            finally
            {
                _isInitializing = false;
            }
        }

        /// <summary>
        /// 네트워크 상태 변경 시 호출
        /// </summary>
        private void OnNetworkStatusChanged(bool isConnected)
        {
            if (!isConnected)
            {
                Debug.LogWarning("[AndroidPermissionHelper] 네트워크 연결 끊김 감지");
                UpdateStatus("네트워크 연결이 끊겼습니다.");
                OnDeConnectedWifi?.Invoke(true);
            }
            else
            {
                Debug.Log("[AndroidPermissionHelper] 네트워크 연결 복구 감지");
                UpdateStatus("네트워크가 복구되었습니다.");
                OnDeConnectedWifi?.Invoke(false);
            }
        }


        /// <summary>
        /// 앱 초기화 메인 로직
        /// </summary>
        private async UniTask InitializeApp()
        {
            // 1단계: 네트워크 연결 확인
            UpdateStatus("네트워크 연결 확인 중...");
            
            if (!CheckNetworkConnection())
            {
                Debug.LogError("[AndroidPermissionHelper] 네트워크 연결 없음");
                OnDeConnectedWifi?.Invoke(true);
                UpdateStatus("네트워크에 연결되어 있지 않습니다.");
                await UniTask.Delay(2000);
                //QuitApp();
                return;
            }

            //todo : 버전 확인
            string versionString = Application.version;
            // 2. 비교를 위해 Version 객체로 변환
            Version current = new Version(versionString);

            string latest = await DataManager.Instance.GetLastVersion();
            Version latestVer = new Version(latest);

            Debug.Log(current.ToString());
            Debug.Log(latestVer.ToString());
            // 3. 논리 연산자로 비교 가능
            if (latestVer > current)
            {
                Debug.Log("새로운 업데이트가 있습니다!");
                UpdateStatus("새로운 업데이트가 있습니다! \n academy.csiimnida.work 사이트에서 다운받아주세요");
                return;
            }
            
            OnDeConnectedWifi?.Invoke(false);

            // 2단계: SMS 권한 요청
            UpdateStatus("SMS 권한 확인 중...");
            
            if (!await RequestSmsPermission())
            {
                Debug.LogError("[AndroidPermissionHelper] SMS 권한 거부됨");
                UpdateStatus("SMS 권한이 필요합니다.");
                await UniTask.Delay(2000);
                //QuitApp();
                return;
            }

            // 3단계: PocketBase 인증 대기
            UpdateStatus("서버 인증 중...");
            
            if (!await WaitForPocketBaseAuthentication())
            {
                Debug.LogError("[AndroidPermissionHelper] 서버 인증 실패");
                UpdateStatus("로그인이 필요합니다.");
                
                // ✅ 로그인 창 열기 및 로그인 성공 콜백 등록
                if (_userAccountUI != null)
                {
                    _userAccountUI.OnLoginSuccess += OnLoginSuccessCallback;
                    _userAccountUI.OpenLoginWindow();
                }
                else
                {
                    Debug.LogError("[AndroidPermissionHelper] UserAccountUI를 찾을 수 없습니다.");
                    await UniTask.Delay(2000);
                    QuitApp();
                }
                
                return;
            }

            // ✅ 인증 성공 후 나머지 초기화 진행
            await ContinueInitialization();
        }

        /// <summary>
        /// ✅ 로그인 성공 후 호출되는 콜백
        /// </summary>
        private void OnLoginSuccessCallback()
        {
            Debug.Log("[AndroidPermissionHelper] 로그인 성공 콜백 받음 - 초기화 재개");
            
            // 콜백 해제
            if (_userAccountUI != null)
            {
                _userAccountUI.OnLoginSuccess -= OnLoginSuccessCallback;
            }

            // 초기화 계속 진행
            _ = ContinueInitialization();
        }

        /// <summary>
        /// ✅ 인증 후 나머지 초기화 로직
        /// </summary>
        private async UniTask ContinueInitialization()
        {
            try
            {
                // 4단계: 화이트리스트 확인
                UpdateStatus("기기 인증 확인 중...");
                Debug.Log(DataManager.Instance.GetUserData() == null);
                Users user = DataManager.Instance.GetUserData();
                if (user.Academy == string.Empty)
                {
                    Debug.LogWarning($"[AndroidPermissionHelper] 등록된 학원이 없습니다.");
                    UpdateStatus("등록된 학원이 없습니다.\n (사이트에서 학원 생성 또는 참가해 주세요.)");
                    await UniTask.Delay(2000);
                    logOutBt.interactable = true;
                    //QuitApp();
                    return;
                }
                
                
                WhiteList whiteListData = await DataManager.Instance.GetWhiteListDataBySsaid(_mySSAID);
                
                if (whiteListData == null)
                {
                    Debug.LogWarning($"[AndroidPermissionHelper] 인증되지 않은 기기 (SSAID: {_mySSAID})");
                    UpdateStatus("인증되지 않은 기기입니다.\n(기기 자동 등록 시도중..)");
                    string deviceName = SystemInfo.deviceModel;
                    Debug.Log("기기 모델: " + deviceName);
                    WhiteList data = new WhiteList()
                    {
                        Academy = user.Academy,
                        IsManaged = false,
                        IsSender = false,
                        Name = SystemInfo.deviceModel,
                        SSAID = _mySSAID,
                };
                    if (await DataManager.Instance.SetWhiteListData(data))
                    {
                        UpdateStatus("기기 등록 성공 재접속 해주세요. \n (기기 설정은 왭에서 가능합니다.)");

                    }
                    else
                    {
                        UpdateStatus("기기 등록 실패");
                        
                    }
                    await UniTask.Delay(2000);
                    logOutBt.interactable = true;
                    //QuitApp();
                    return;
                }

                Debug.Log($"[AndroidPermissionHelper] ✅ 인증된 기기 - 이름: {whiteListData.Name}, 송신자: {whiteListData.IsSender}, 관리: {whiteListData.IsManaged}");

                // 5단계: 화이트리스트 통과 후 명시적으로 학생 데이터 로드
                UpdateStatus("학생 데이터 로드 중...");
                
                bool dataLoadSuccess = await DataManager.Instance.InitializeDataExplicitly();
                
                if (!dataLoadSuccess)
                {
                    Debug.LogError("[AndroidPermissionHelper] 학생 데이터 로드 실패");
                    UpdateStatus("학생 데이터를 불러올 수 없습니다.");
                    await UniTask.Delay(2000);
                    logOutBt.interactable = true;
                    //QuitApp();
                    return;
                }

                Debug.Log($"[AndroidPermissionHelper] ✅ 학생 데이터 로드 완료");

                // 6단계: 출석 이벤트 구독 및 씬 전환
                UpdateStatus("초기화 완료!");
                
                if (whiteListData.IsManaged)
                {
                    // 관리 모드 - 출석 이벤트 구독
                    DataManager.Instance.CallBackEvent(whiteListData.IsSender);
                    
                    Debug.Log("[AndroidPermissionHelper] → Sender 씬으로 이동");
                    await UniTask.Delay(500);
                    SceneManager.LoadScene("Sender");
                }
                else
                {
                    // 일반 모드
                    Debug.Log("[AndroidPermissionHelper] → Num 씬으로 이동");
                    await UniTask.Delay(500);
                    SceneManager.LoadScene("Num");
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"[AndroidPermissionHelper] ContinueInitialization 오류: {ex.Message}\n{ex.StackTrace}");
                UpdateStatus("초기화 중 오류가 발생했습니다.");
                await UniTask.Delay(2000);
                QuitApp();
            }
        }

        /// <summary>
        /// 네트워크 연결 확인
        /// </summary>
        private bool CheckNetworkConnection()
        {
            if (Application.internetReachability == NetworkReachability.NotReachable)
            {
                Debug.LogWarning("[AndroidPermissionHelper] 인터넷 연결 없음");
                return false;
            }

            Debug.Log($"[AndroidPermissionHelper] 네트워크 연결됨: {Application.internetReachability}");
            return true;
        }

        /// <summary>
        /// PocketBase 인증 대기
        /// </summary>
        private async UniTask<bool> WaitForPocketBaseAuthentication()
        {
            // 이미 로그인되어 있는지 확인
            if (DataManager.Instance.pocketBaseManager.IsLoggedIn())
            {
                Debug.Log("[AndroidPermissionHelper] 이미 인증됨");
                return true;
            }

            Debug.Log("[AndroidPermissionHelper] PocketBase 자동 로그인 대기 중...");

            // 자동 로그인 시도 (최대 10초 대기)
            int maxAttempts = 30; // 10초 (100ms * 100)
            int attempts = 0;

            while (attempts < maxAttempts)
            {
                if (DataManager.Instance.pocketBaseManager.IsLoggedIn())
                {
                    Debug.Log($"[AndroidPermissionHelper] ✅ 자동 로그인 성공 (시도: {attempts})");
                    return true;
                }

                await UniTask.Delay(100);
                attempts++;

                // 진행 상황 표시
                if (attempts % 3 == 0)
                {
                    UpdateStatus($"서버 인증 중... ({attempts / 3}/10)");
                }
            }

            Debug.LogWarning("[AndroidPermissionHelper] PocketBase 자동 로그인 시간 초과");
            return false;
        }

        /// <summary>
        /// SMS 권한 요청
        /// </summary>
        public async UniTask<bool> RequestSmsPermission()
        {
            if (Application.platform != RuntimePlatform.Android)
            {
                Debug.LogWarning("[AndroidPermissionHelper] SMS 권한 요청은 Android에서만 필요합니다.");
                isPermissionGranted = true;
                return true;
            }

            // 이미 권한이 부여되었는지 확인
            if (CheckPermission(Permission_Send_Sms))
            {
                Debug.Log("[AndroidPermissionHelper] SMS 권한 이미 부여됨");
                isPermissionGranted = true;
                return true;
            }

            // 권한 요청
            Debug.Log("[AndroidPermissionHelper] SMS 권한 요청 중...");
            
            if (!await RequestPermissionUniTask(Permission_Send_Sms))
            {
                Debug.LogError("[AndroidPermissionHelper] SMS 권한 거부됨");
                isPermissionGranted = false;
                return false;
            }

            Debug.Log("[AndroidPermissionHelper] ✅ SMS 권한 부여됨");
            isPermissionGranted = true;
            return true;
        }

        /// <summary>
        /// 권한 상태 확인
        /// </summary>
        private bool CheckPermission(string permission)
        {
            if (Application.platform != RuntimePlatform.Android)
            {
                return true;
            }

            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                {
                    int permissionCheck = activity.Call<int>("checkSelfPermission", permission);
                    return permissionCheck == 0; // PERMISSION_GRANTED
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"[AndroidPermissionHelper] 권한 확인 오류: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// 권한 요청 (UniTask 버전)
        /// </summary>
        private async UniTask<bool> RequestPermissionUniTask(string permission)
        {
            Debug.Log($"[AndroidPermissionHelper] {permission} 권한 요청 중...");

            Permission.RequestUserPermission(permission);

            // 사용자의 응답 대기 (최대 30초)
            int timeout = 300;
            int attempts = 0;

            while (attempts < timeout)
            {
                if (Permission.HasUserAuthorizedPermission(permission))
                {
                    Debug.Log($"[AndroidPermissionHelper] ✅ {permission} 권한 승인됨");
                    return true;
                }

                await UniTask.Delay(100);
                attempts++;
            }

            Debug.LogWarning($"[AndroidPermissionHelper] {permission} 권한 요청 시간 초과 또는 거부됨");
            return false;
        }

        /// <summary>
        /// 상태 텍스트 업데이트
        /// </summary>
        private void UpdateStatus(string message)
        {
            Debug.Log($"[AndroidPermissionHelper] [상태] {message}");
            
            if (statusText != null)
            {
                statusText.text = message;
            }
        }

        /// <summary>
        /// 앱 종료
        /// </summary>
        private void QuitApp()
        {
            Debug.Log("[AndroidPermissionHelper] 앱 종료");

#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#elif UNITY_ANDROID
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var currentActivity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                {
                    currentActivity.Call<bool>("moveTaskToBack", true);
                }
                
                Application.Quit();
            }
            catch (Exception ex)
            {
                Debug.LogError($"[AndroidPermissionHelper] 앱 종료 오류: {ex.Message}");
                Application.Quit();
            }
#else
            Application.Quit();
#endif
        }

        /// <summary>
        /// 앱 재시작
        /// </summary>
        public void RestartApp()
        {
            Debug.Log("[AndroidPermissionHelper] 앱 재시작");
            SceneManager.LoadScene(SceneManager.GetActiveScene().name);
        }

        private void OnDestroy()
        {
            _isInitializing = false;
            if (DataManager.Instance != null && DataManager.Instance.pocketBaseManager != null)
            {
                DataManager.Instance.pocketBaseManager.OnNetworkStatusChanged -= OnNetworkStatusChanged;
            }
            // ✅ 콜백 해제
            if (_userAccountUI != null)
            {
                _userAccountUI.OnLoginSuccess -= OnLoginSuccessCallback;
            }
        }
    }
}