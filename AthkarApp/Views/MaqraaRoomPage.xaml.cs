using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using AthkarApp.Services;
using AthkarApp.Models;
using AgoraIO.Media;

namespace AthkarApp.Views
{
    public partial class MaqraaRoomPage : ContentPage
    {
        private readonly MaqraaService _maqraaService;
        private readonly IMushafPageImageService? _pageImageService;
        private MaqraaSession _session;
        private MaqraaParticipant _currentUser;

        private IDisposable? _sessionListener;
        private IDisposable? _participantsListener;
        private IDisposable? _chatListener;
        private IDispatcherTimer? _clockTimer;

        private int _currentPage = 1;
        private string _currentSurah = "الفاتحة";

        public ObservableCollection<MaqraaParticipant> Participants { get; set; } = new ObservableCollection<MaqraaParticipant>();
        public ObservableCollection<MaqraaChatMessage> ChatMessages { get; set; } = new ObservableCollection<MaqraaChatMessage>();

        public bool IsCurrentUserSheikh => _currentUser?.IsSheikh ?? false;
        public bool IsCurrentUserNotSheikh => !IsCurrentUserSheikh;

        public Command<MaqraaParticipant> ToggleMuteCommand { get; }

        public MaqraaRoomPage(MaqraaService maqraaService, MaqraaSession session, MaqraaParticipant currentUser)
        {
            InitializeComponent();
            _maqraaService = maqraaService;
            _session = session;
            _currentUser = currentUser;

            // Resolve Page Image Service if available
            try
            {
                _pageImageService = IPlatformApplication.Current?.Services.GetService<IMushafPageImageService>();
            }
            catch { }

            RoomTitleLabel.Text = $"مقرأة الشيخ: {session.SheikhName}";
            _currentPage = Math.Max(1, session.CurrentPageNumber);
            _currentSurah = string.IsNullOrEmpty(session.CurrentSurahName) ? "الفاتحة" : session.CurrentSurahName;

            ToggleMuteCommand = new Command<MaqraaParticipant>(async (p) => await OnToggleMute(p));

            BindingContext = this;
            ParticipantsList.ItemsSource = Participants;
            ChatMessagesList.ItemsSource = ChatMessages;

            UpdateFooterButtonsUI();

            // Setup Agora HTML in WebView
            var htmlSource = new HtmlWebViewSource
            {
                Html = BuildAgoraHtmlSource()
            };
#if ANDROID
            htmlSource.BaseUrl = "https://localhost/";
#endif
            AgoraWebView.Source = htmlSource;
            AgoraWebView.Navigated += AgoraWebView_Navigated;
        }

        protected override async void OnAppearing()
        {
            base.OnAppearing();

            // Request Microphone permission
            try
            {
                var status = await Permissions.CheckStatusAsync<Permissions.Microphone>();
                if (status != PermissionStatus.Granted)
                {
                    status = await Permissions.RequestAsync<Permissions.Microphone>();
                    if (status != PermissionStatus.Granted)
                    {
                        await DisplayAlert("تنبيه المايكروفون", "يحتاج التطبيق لصلاحية المايكروفون لتتمكن من التحدث والاستماع في المقرأة.", "حسناً");
                    }
                }
            }
            catch { }

            // Load Initial Mushaf Page
            await LoadMushafPageAsync(_currentPage);

            // Populate initial participants
            if (_session.Participants != null && !Participants.Any())
            {
                foreach (var p in _session.Participants.Values)
                {
                    Participants.Add(p);
                }
                UpdateQueueRanking();
            }

            // Setup Listeners
            StartListeners();

            // Start room clock timer (for duration & speaker countdown)
            StartRoomClock();
        }

        private void StartListeners()
        {
            // 1. Session Updates (Page sync, Tajweed Notice, Chat Lock)
            _sessionListener ??= _maqraaService.ListenToSessionUpdates(_session.SessionId, (updatedSession) =>
            {
                MainThread.BeginInvokeOnMainThread(async () =>
                {
                    if (updatedSession == null) return;
                    _session = updatedSession;

                    // Sync Page if changed by Sheikh or Speaker
                    if (updatedSession.CurrentPageNumber > 0 && updatedSession.CurrentPageNumber != _currentPage)
                    {
                        _currentPage = updatedSession.CurrentPageNumber;
                        _currentSurah = updatedSession.CurrentSurahName;
                        await LoadMushafPageAsync(_currentPage);
                    }

                    // Sync Tajweed Notice
                    if (!string.IsNullOrEmpty(updatedSession.TajweedNotice))
                    {
                        TajweedNoticeLabel.Text = updatedSession.TajweedNotice;
                        TajweedNoticeFrame.IsVisible = true;
                    }
                    else
                    {
                        TajweedNoticeFrame.IsVisible = false;
                    }

                    // Update Chat Entry state
                    ChatMessageEntry.IsEnabled = updatedSession.IsChatEnabled || IsCurrentUserSheikh;
                    ChatMessageEntry.Placeholder = updatedSession.IsChatEnabled 
                        ? "اكتب رسالة أو استفساراً..." 
                        : "المحادثة مقفلة مؤقتاً من قبل الشيخ";
                });
            });

            // 2. Participants Updates (Mic, Hand, Queue)
            _participantsListener ??= _maqraaService.ListenToParticipantsUpdates(_session.SessionId, (participant, eventType) =>
            {
                MainThread.BeginInvokeOnMainThread(async () =>
                {
                    if (eventType == Firebase.Database.Streaming.FirebaseEventType.Delete)
                    {
                        var toRemove = Participants.FirstOrDefault(p => p.ParticipantId == participant.ParticipantId);
                        if (toRemove != null) Participants.Remove(toRemove);
                    }
                    else
                    {
                        var existing = Participants.FirstOrDefault(p => p.ParticipantId == participant.ParticipantId);
                        if (existing != null)
                        {
                            int index = Participants.IndexOf(existing);
                            Participants[index] = participant;
                        }
                        else
                        {
                            Participants.Add(participant);
                        }

                        // Local User Sync
                        if (participant.ParticipantId == _currentUser.ParticipantId)
                        {
                            _currentUser = participant;
                            string isMutedStr = participant.IsMuted ? "true" : "false";
                            try { await AgoraWebView.EvaluateJavaScriptAsync($"setLocalMute({isMutedStr})"); } catch { }
                            UpdateFooterButtonsUI();
                        }
                    }

                    UpdateQueueRanking();
                    UpdateActiveSpeakerStatus();
                    StudentsCountLabel.Text = $"{Participants.Count(p => !p.IsSheikh)} طالب";
                });
            });

            // 3. Chat Messages Listener
            _chatListener ??= _maqraaService.ListenToChatUpdates(_session.SessionId, (message) =>
            {
                MainThread.BeginInvokeOnMainThread(() =>
                {
                    if (!ChatMessages.Any(m => m.MessageId == message.MessageId))
                    {
                        ChatMessages.Add(message);
                        if (ChatMessages.Count > 0)
                        {
                            ChatMessagesList.ScrollTo(ChatMessages.Last(), position: ScrollToPosition.End, animate: true);
                        }
                    }
                });
            });
        }

        private void StartRoomClock()
        {
            _clockTimer = Dispatcher.CreateTimer();
            _clockTimer.Interval = TimeSpan.FromSeconds(1);
            _clockTimer.Tick += (s, e) =>
            {
                // Update Session remaining time
                var remaining = _session.EndTime - DateTime.UtcNow;
                if (remaining.TotalSeconds > 0)
                {
                    RoomTimerLabel.Text = $"⏱️ متبقي {remaining:mm\\:ss}";
                }
                else
                {
                    RoomTimerLabel.Text = "الجلسة انتهت";
                }

                // Update Active Speaker Time
                var speaker = Participants.FirstOrDefault(p => p.IsSpeaking && !p.IsSheikh);
                if (speaker != null)
                {
                    ActiveSpeakerFrame.IsVisible = true;
                    TimeSpan elapsed = TimeSpan.Zero;
                    if (_session.CurrentSpeakerStartTime.HasValue)
                    {
                        elapsed = DateTime.UtcNow - _session.CurrentSpeakerStartTime.Value;
                    }
                    var maxDuration = TimeSpan.FromMinutes(_session.MaxRecitationMinutes > 0 ? _session.MaxRecitationMinutes : 5);
                    var speakerRemaining = maxDuration - elapsed;

                    if (speakerRemaining.TotalSeconds > 0)
                    {
                        ActiveSpeakerLabel.Text = $"يقرأ الآن: {speaker.Name} (متبقي {speakerRemaining:mm\\:ss})";
                    }
                    else
                    {
                        ActiveSpeakerLabel.Text = $"انتهى وقت تلاوة: {speaker.Name} ⚠️";
                    }
                }
                else
                {
                    ActiveSpeakerFrame.IsVisible = false;
                }
            };
            _clockTimer.Start();
        }

        // ==================== TABS MANAGEMENT ====================

        private void OnTabMushafClicked(object sender, EventArgs e)
        {
            MushafView.IsVisible = true;
            QueueView.IsVisible = false;
            ChatView.IsVisible = false;

            TabMushafBtn.BackgroundColor = Color.FromArgb("#2D6A32");
            TabMushafBtn.TextColor = Colors.White;
            TabQueueBtn.BackgroundColor = Colors.Transparent;
            TabQueueBtn.TextColor = Color.FromArgb("#B0BEC5");
            TabChatBtn.BackgroundColor = Colors.Transparent;
            TabChatBtn.TextColor = Color.FromArgb("#B0BEC5");
        }

        private void OnTabQueueClicked(object sender, EventArgs e)
        {
            MushafView.IsVisible = false;
            QueueView.IsVisible = true;
            ChatView.IsVisible = false;

            TabQueueBtn.BackgroundColor = Color.FromArgb("#2D6A32");
            TabQueueBtn.TextColor = Colors.White;
            TabMushafBtn.BackgroundColor = Colors.Transparent;
            TabMushafBtn.TextColor = Color.FromArgb("#B0BEC5");
            TabChatBtn.BackgroundColor = Colors.Transparent;
            TabChatBtn.TextColor = Color.FromArgb("#B0BEC5");
        }

        private void OnTabChatClicked(object sender, EventArgs e)
        {
            MushafView.IsVisible = false;
            QueueView.IsVisible = false;
            ChatView.IsVisible = true;

            TabChatBtn.BackgroundColor = Color.FromArgb("#2D6A32");
            TabChatBtn.TextColor = Colors.White;
            TabMushafBtn.BackgroundColor = Colors.Transparent;
            TabMushafBtn.TextColor = Color.FromArgb("#B0BEC5");
            TabQueueBtn.BackgroundColor = Colors.Transparent;
            TabQueueBtn.TextColor = Color.FromArgb("#B0BEC5");
        }

        // ==================== MUSHAF SYNCHRONIZATION ====================

        private async Task LoadMushafPageAsync(int pageNumber)
        {
            if (pageNumber < 1) pageNumber = 1;
            if (pageNumber > 604) pageNumber = 604;
            _currentPage = pageNumber;

            MushafPageLabel.Text = $"صفحة {pageNumber}";
            if (_pageImageService != null)
            {
                var info = _pageImageService.GetPageInfo(pageNumber);
                if (info != null && !string.IsNullOrEmpty(info.SurahName))
                {
                    _currentSurah = info.SurahName.StartsWith("سورة") ? info.SurahName : $"سورة {info.SurahName}";
                }
            }
            MushafSurahLabel.Text = _currentSurah;

            PageLoadingIndicator.IsRunning = true;
            PageLoadingIndicator.IsVisible = true;

            try
            {
                string? cachedPath = null;
                if (_pageImageService != null)
                {
                    cachedPath = await _pageImageService.GetPageImagePathAsync(pageNumber, false);
                }

                if (!string.IsNullOrEmpty(cachedPath) && System.IO.File.Exists(cachedPath))
                {
                    MushafImage.Source = ImageSource.FromFile(cachedPath);
                }
                else
                {
                    // Fallback to Quran Cloud / KSU CDN
                    string webUrl = $"https://quran.ksu.edu.sa/png_pages_v2/{pageNumber:D3}.png";
                    MushafImage.Source = ImageSource.FromUri(new Uri(webUrl));
                }
            }
            catch
            {
                string webUrl = $"https://quran.ksu.edu.sa/png_pages_v2/{pageNumber:D3}.png";
                MushafImage.Source = ImageSource.FromUri(new Uri(webUrl));
            }
            finally
            {
                PageLoadingIndicator.IsRunning = false;
                PageLoadingIndicator.IsVisible = false;
            }
        }

        private void OnMushafImageLoaded(object? sender, EventArgs e)
        {
            PageLoadingIndicator.IsRunning = false;
            PageLoadingIndicator.IsVisible = false;
        }

        private async void OnNextPageClicked(object sender, EventArgs e)
        {
            // Only Sheikh or current unmuted speaker can turn page for the room
            if (!IsCurrentUserSheikh && _currentUser.IsMuted)
            {
                await DisplayAlert("تنبيه", "الشيخ أو الطالب القارئ فقط يمكنهما تقليب المصحف المتزامن.", "حسناً");
                return;
            }

            if (_currentPage < 604)
            {
                _currentPage++;
                await _maqraaService.UpdateMushafStateAsync(_session.SessionId, _currentPage, _currentSurah);
                await LoadMushafPageAsync(_currentPage);
            }
        }

        private async void OnPrevPageClicked(object sender, EventArgs e)
        {
            if (!IsCurrentUserSheikh && _currentUser.IsMuted)
            {
                await DisplayAlert("تنبيه", "الشيخ أو الطالب القارئ فقط يمكنهما تقليب المصحف المتزامن.", "حسناً");
                return;
            }

            if (_currentPage > 1)
            {
                _currentPage--;
                await _maqraaService.UpdateMushafStateAsync(_session.SessionId, _currentPage, _currentSurah);
                await LoadMushafPageAsync(_currentPage);
            }
        }

        // ==================== TAJWEED ALERTS ====================

        private async void OnSendTajweedNoticeClicked(object sender, EventArgs e)
        {
            if (!IsCurrentUserSheikh) return;

            string notice = await DisplayPromptAsync(
                "تنبيه تجويدي فوري ✏️", 
                "اكتب تنبيهاً تجويدياً أو ملاحظة على التلاوة لجميع الطلاب في الغرفة:",
                "إرسال للجميع", 
                "إلغاء", 
                "مثال: انتبه لحكم الإدغام بغنة في قوله تعالى...");

            if (!string.IsNullOrWhiteSpace(notice))
            {
                await _maqraaService.SetTajweedNoticeAsync(_session.SessionId, notice.Trim());
            }
        }

        private void OnDismissTajweedNotice(object sender, EventArgs e)
        {
            TajweedNoticeFrame.IsVisible = false;
        }

        // ==================== SMART QUEUE & ROLES ====================

        private void UpdateQueueRanking()
        {
            // Order students by hand raised time
            var handsRaised = Participants
                .Where(p => !p.IsSheikh && p.IsHandRaised)
                .OrderBy(p => p.HandRaisedAt ?? DateTime.MaxValue)
                .ToList();

            for (int i = 0; i < handsRaised.Count; i++)
            {
                handsRaised[i].QueueOrder = i + 1;
            }

            // Update primary button text for student to show their position
            if (IsCurrentUserNotSheikh)
            {
                if (_currentUser.IsHandRaised)
                {
                    var myRank = handsRaised.FindIndex(p => p.ParticipantId == _currentUser.ParticipantId) + 1;
                    PrimaryActionBtn.Text = myRank > 0 ? $"دورك في الطابور: #{myRank} ✋" : "خفض اليد ✋";
                    PrimaryActionBtn.BackgroundColor = Color.FromArgb("#F57C00");
                }
                else
                {
                    PrimaryActionBtn.Text = "طلب الدور (رفع اليد ✋)";
                    PrimaryActionBtn.BackgroundColor = Color.FromArgb("#2E7D32");
                }
            }
        }

        private void UpdateActiveSpeakerStatus()
        {
            var speaker = Participants.FirstOrDefault(p => p.IsSpeaking && !p.IsSheikh);
            ActiveSpeakerFrame.IsVisible = speaker != null;
        }

        private async Task OnToggleMute(MaqraaParticipant participant)
        {
            if (!IsCurrentUserSheikh) return;

            bool newMuteState = !participant.IsMuted;
            await _maqraaService.ToggleStudentMuteAsync(_session.SessionId, participant.ParticipantId, newMuteState);
        }

        private async void OnNextQueueStudentClicked(object sender, EventArgs e)
        {
            if (!IsCurrentUserSheikh) return;

            // Find current speaking student and mute them
            var currentSpeaker = Participants.FirstOrDefault(p => p.IsSpeaking && !p.IsSheikh);
            if (currentSpeaker != null)
            {
                await _maqraaService.ToggleStudentMuteAsync(_session.SessionId, currentSpeaker.ParticipantId, true);
            }

            // Find next student in queue (lowest queue order)
            var nextStudent = Participants
                .Where(p => !p.IsSheikh && p.IsHandRaised)
                .OrderBy(p => p.HandRaisedAt ?? DateTime.MaxValue)
                .FirstOrDefault();

            if (nextStudent != null)
            {
                await _maqraaService.ToggleStudentMuteAsync(_session.SessionId, nextStudent.ParticipantId, false);
                await DisplayAlert("الدور التالي", $"تم فتح المايك للطالب: {nextStudent.Name}", "حسناً");
            }
            else
            {
                await DisplayAlert("الطابور فارغ", "لا يوجد طلاب رافعين أيديهم في الوقت الحالي.", "حسناً");
            }
        }

        // ==================== EVALUATION & GRADING ====================

        private async void OnFinishAndGradeClicked(object sender, EventArgs e)
        {
            var currentSpeaker = Participants.FirstOrDefault(p => p.IsSpeaking && !p.IsSheikh);
            if (currentSpeaker != null)
            {
                await EvaluateStudentAsync(currentSpeaker);
            }
        }

        private async void OnEvaluateStudentRowClicked(object sender, EventArgs e)
        {
            if (sender is Button btn && btn.CommandParameter is MaqraaParticipant student)
            {
                await EvaluateStudentAsync(student);
            }
        }

        private async Task EvaluateStudentAsync(MaqraaParticipant student)
        {
            string action = await DisplayActionSheet(
                $"تقييم تلاوة الطالب: {student.Name}",
                "إلغاء",
                null,
                "⭐⭐⭐ متقن وماهر بالتجويد",
                "⭐⭐ جيد جداً (أخطاء يسيرة)",
                "⭐ يحتاج مراجعة وتكرار");

            if (string.IsNullOrEmpty(action) || action == "إلغاء") return;

            string notes = await DisplayPromptAsync(
                "ملاحظات التجويد",
                "اكتب توجيهاً للطالب حول مواضع الخطأ وأحكام التجويد (اختياري):",
                "حفظ التقييم",
                "تخطي");

            var eval = new MaqraaEvaluation
            {
                SessionId = _session.SessionId,
                StudentId = student.ParticipantId,
                StudentName = student.Name,
                SheikhName = _session.SheikhName,
                SurahName = _currentSurah,
                PageNumber = _currentPage,
                Rating = action,
                TajweedNotes = notes ?? string.Empty
            };

            await _maqraaService.SaveEvaluationAsync(eval);

            // Mute speaker after finishing
            await _maqraaService.ToggleStudentMuteAsync(_session.SessionId, student.ParticipantId, true);

            await DisplayAlert("تم التقييم بنجاح 🎉", $"تم حفظ تقييم الطالب {student.Name} وإرسال التقرير لملفه.", "ممتاز");
        }

        // ==================== IN-ROOM LIVE CHAT ====================

        private async void OnSendChatMessageClicked(object sender, EventArgs e)
        {
            if (!_session.IsChatEnabled && !IsCurrentUserSheikh)
            {
                await DisplayAlert("تنبيه", "المحادثة مقفلة حالياً من قبل الشيخ.", "حسناً");
                return;
            }

            string text = ChatMessageEntry.Text?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(text)) return;

            var msg = new MaqraaChatMessage
            {
                SenderId = _currentUser.ParticipantId,
                SenderName = _currentUser.Name,
                IsSheikh = _currentUser.IsSheikh,
                Text = text,
                Timestamp = DateTime.UtcNow
            };

            ChatMessageEntry.Text = string.Empty;
            await _maqraaService.SendChatMessageAsync(_session.SessionId, msg);
        }

        private async void OnToggleChatLockClicked(object sender, EventArgs e)
        {
            if (!IsCurrentUserSheikh) return;

            bool newState = !_session.IsChatEnabled;
            await _maqraaService.ToggleChatEnabledAsync(_session.SessionId, newState);
            ToggleChatLockBtn.Text = newState ? "قفل الشات 🔒" : "فتح الشات 🔓";
            ToggleChatLockBtn.BackgroundColor = newState ? Color.FromArgb("#C62828") : Color.FromArgb("#2E7D32");
        }

        // ==================== FOOTER QUICK ACTIONS ====================

        private void UpdateFooterButtonsUI()
        {
            if (IsCurrentUserSheikh)
            {
                PrimaryActionBtn.Text = _currentUser.IsMuted ? "فتح مايك الشيخ 🎙️" : "كتم مايك الشيخ 🔇";
                PrimaryActionBtn.BackgroundColor = _currentUser.IsMuted ? Color.FromArgb("#D32F2F") : Color.FromArgb("#2E7D32");
                SecondaryActionBtn.Text = "تنبيه تجويد ✏️";
                SecondaryActionBtn.IsVisible = true;
            }
            else
            {
                SecondaryActionBtn.IsVisible = false;
                UpdateQueueRanking();
            }
        }

        private async void OnPrimaryActionClicked(object sender, EventArgs e)
        {
            if (IsCurrentUserSheikh)
            {
                bool newMute = !_currentUser.IsMuted;
                await _maqraaService.ToggleStudentMuteAsync(_session.SessionId, _currentUser.ParticipantId, newMute);
            }
            else
            {
                // Toggle Student Hand Raised
                bool newHand = !_currentUser.IsHandRaised;
                await _maqraaService.ToggleHandRaisedAsync(_session.SessionId, _currentUser.ParticipantId, newHand);
            }
        }

        private void OnSecondaryActionClicked(object sender, EventArgs e)
        {
            if (IsCurrentUserSheikh)
            {
                OnSendTajweedNoticeClicked(sender, e);
            }
        }

        // ==================== AGORA WEBRTC ENGINE ====================

        private string BuildAgoraHtmlSource()
        {
            return @"<!DOCTYPE html>
<html>
<head>
    <meta charset='utf-8'>
    <meta name='viewport' content='width=device-width, initial-scale=1'>
    <script src='https://download.agora.io/sdk/release/AgoraRTC_N.js'></script>
</head>
<body>
    <script>
        var client;
        var localAudioTrack;
        var isJoined = false;

        async function initAgora(appId, token, channel, uid) {
            try {
                let retries = 0;
                while (typeof AgoraRTC === 'undefined' && retries < 50) {
                    await new Promise(r => setTimeout(r, 100));
                    retries++;
                }

                if (typeof AgoraRTC === 'undefined') {
                    return 'ERROR: Agora SDK failed to load.';
                }

                client = AgoraRTC.createClient({ mode: 'rtc', codec: 'vp8' });
                client.on('user-published', async (user, mediaType) => {
                    await client.subscribe(user, mediaType);
                    if (mediaType === 'audio') user.audioTrack.play();
                });
                await client.join(appId, channel, token || null, uid);
                localAudioTrack = await AgoraRTC.createMicrophoneAudioTrack();
                await client.publish([localAudioTrack]);
                isJoined = true;
                return 'SUCCESS';
            } catch (e) { 
                return 'ERROR: ' + e.toString(); 
            }
        }

        async function setLocalMute(isMuted) {
            if (localAudioTrack) {
                await localAudioTrack.setMuted(isMuted);
            }
        }

        async function leaveChannel() {
            try {
                if (localAudioTrack) {
                    localAudioTrack.stop();
                    localAudioTrack.close();
                }
                if (client) {
                    await client.leave();
                }
            } catch (e) {}
        }
    </script>
</body>
</html>";
        }

        private async void AgoraWebView_Navigated(object? sender, WebNavigatedEventArgs e)
        {
            try
            {
                string appId = "a7a563745f7e4c8bac350c814708cab8";
                string appCert = "37c3a8bd02ae483ca3be61187d43a20a";
                string channel = _session.SessionId;
                string uid = _currentUser.ParticipantId;

                uint privilegeTs = (uint)(DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 86400);
                string token = RtcTokenBuilder.buildTokenWithUserAccount(appId, appCert, channel, uid, RtcTokenBuilder.Role.RolePublisher, privilegeTs);

                string result = await AgoraWebView.EvaluateJavaScriptAsync($"initAgora('{appId}', '{token}', '{channel}', '{uid}')");

                if (!string.IsNullOrEmpty(result) && result.Contains("ERROR"))
                {
                    System.Diagnostics.Debug.WriteLine($"Agora Initialization Error: {result}");
                }

                if (!_currentUser.IsSheikh)
                {
                    await AgoraWebView.EvaluateJavaScriptAsync("setLocalMute(true)");
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Agora exception: {ex.Message}");
            }
        }

        // ==================== LIFECYCLE & CLEANUP ====================

        private async void OnLeaveClicked(object sender, EventArgs e)
        {
            bool confirm = await DisplayAlert("مغادرة المقرأة", "هل أنت متأكد من مغادرة الجلسة؟", "نعم، مغادرة", "البقاء");
            if (!confirm) return;

            CleanupSession();

            if (IsCurrentUserSheikh)
            {
                await _maqraaService.EndSessionAsync(_session.SessionId);
            }
            else
            {
                await _maqraaService.LeaveSessionAsync(_session.SessionId, _currentUser.ParticipantId);
            }

            await Navigation.PopAsync();
        }

        private void CleanupSession()
        {
            _clockTimer?.Stop();
            _sessionListener?.Dispose();
            _participantsListener?.Dispose();
            _chatListener?.Dispose();
            try { AgoraWebView.EvaluateJavaScriptAsync("leaveChannel()"); } catch { }
        }

        protected override void OnDisappearing()
        {
            base.OnDisappearing();
            CleanupSession();
        }

        protected override bool OnBackButtonPressed()
        {
            OnLeaveClicked(this, EventArgs.Empty);
            return true;
        }
    }
}
