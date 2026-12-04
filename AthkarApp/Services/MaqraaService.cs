using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Firebase.Database;
using Firebase.Database.Query;
using AthkarApp.Models;

namespace AthkarApp.Services
{
    public class MaqraaService
    {
        private readonly FirebaseClient _firebaseClient;
        private const string FirebaseUrl = "https://poweracademy-8f7e2-default-rtdb.firebaseio.com/";

        public MaqraaService()
        {
            _firebaseClient = new FirebaseClient(FirebaseUrl);
        }

        // إنشاء مقرأة جديدة (يستخدمها الشيخ)
        public async Task<MaqraaSession> CreateSessionAsync(string sheikhName, string password, int maxStudents, int durationMinutes, DateTime startTime, bool hasStarted)
        {
            // Generate a random 6-character room code
            var random = new Random();
            const string chars = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
            var code = new string(Enumerable.Repeat(chars, 6).Select(s => s[random.Next(s.Length)]).ToArray());

            var session = new MaqraaSession
            {
                SessionId = "MQ-" + code,
                SheikhName = sheikhName,
                Password = password,
                MaxStudents = maxStudents,
                CurrentStudentsCount = 0,
                StartTime = startTime,
                EndTime = startTime.AddMinutes(durationMinutes),
                IsActive = true,
                HasStarted = hasStarted,
                CurrentPageNumber = 1,
                CurrentSurahName = "الفاتحة",
                IsChatEnabled = true,
                MaxRecitationMinutes = 5,
                Participants = new Dictionary<string, MaqraaParticipant>()
            };

            // Add Sheikh as the first participant
            var sheikhParticipant = new MaqraaParticipant
            {
                ParticipantId = "Sheikh-" + Guid.NewGuid().ToString().Substring(0, 8),
                Name = sheikhName,
                IsSheikh = true,
                IsMuted = false,
                IsSpeaking = true,
                JoinedAt = DateTime.UtcNow
            };

            session.Participants.Add(sheikhParticipant.ParticipantId, sheikhParticipant);

            await _firebaseClient
                .Child("MaqraaSessions")
                .Child(session.SessionId)
                .PutAsync(session);

            return session;
        }

        // جلب المقاريء النشطة للطلاب
        public async Task<List<MaqraaSession>> GetActiveSessionsAsync()
        {
            var result = await _firebaseClient
                .Child("MaqraaSessions")
                .OnceAsync<MaqraaSession>();

            var activeSessions = new List<MaqraaSession>();
            foreach (var item in result)
            {
                var session = item.Object;
                
                // حذف الجلسة من قاعدة البيانات إذا انتهى وقتها
                if (session.EndTime.ToUniversalTime() < DateTime.UtcNow)
                {
                    try
                    {
                        await _firebaseClient.Child("MaqraaSessions").Child(session.SessionId).DeleteAsync();
                    }
                    catch { }
                    continue;
                }

                if (session.IsActive)
                {
                    int studentsCount = session.Participants?.Values.Count(p => !p.IsSheikh) ?? 0;
                    session.CurrentStudentsCount = studentsCount;
                    activeSessions.Add(session);
                }
            }
            return activeSessions;
        }

        public async Task<MaqraaSession?> GetSessionAsync(string sessionId)
        {
            return await _firebaseClient
                .Child("MaqraaSessions")
                .Child(sessionId)
                .OnceSingleAsync<MaqraaSession>();
        }

        // انضمام طالب للمقرأة
        public async Task<MaqraaParticipant?> JoinSessionAsync(string sessionId, string studentName, string deviceId)
        {
            var session = await GetSessionAsync(sessionId);
            if (session == null || !session.IsActive) return null;

            if (!session.HasStarted) return null; // Room not started yet

<<<<<<< HEAD
            // التحقق من وجود الطالب مسبقاً (إما بنفس الآي دي أو نفس الاسم) ليرجع بنفس إعداداته (مثل حالة المايك ورفع اليد)
            var existingStudent = session.Participants?.Values.FirstOrDefault(p => !p.IsSheikh && (p.ParticipantId == deviceId || p.Name == studentName));
            if (existingStudent != null)
            {
                existingStudent.Name = studentName; // تحديث الاسم في حال تم تغييره
=======
            var existingStudent = session.Participants?.Values.FirstOrDefault(p => !p.IsSheikh && (p.ParticipantId == deviceId || p.Name == studentName));
            if (existingStudent != null)
            {
                existingStudent.Name = studentName;
>>>>>>> 5df269d ( my add and modifiy)
                await _firebaseClient
                    .Child("MaqraaSessions")
                    .Child(sessionId)
                    .Child("Participants")
                    .Child(existingStudent.ParticipantId)
                    .PutAsync(existingStudent);
                return existingStudent;
            }

            int studentsCount = session.Participants?.Values.Count(p => !p.IsSheikh) ?? 0;
            if (studentsCount >= session.MaxStudents) return null;

            var participant = new MaqraaParticipant
            {
                ParticipantId = deviceId,
                Name = studentName,
                IsSheikh = false,
                IsMuted = true,
                IsSpeaking = false,
                JoinedAt = DateTime.UtcNow
            };

            await _firebaseClient
                .Child("MaqraaSessions")
                .Child(sessionId)
                .Child("Participants")
                .Child(deviceId)
                .PutAsync(participant);

            return participant;
        }

        // انضمام الشيخ للمقرأة (لإعادة الدخول)
        public async Task<MaqraaParticipant?> JoinSessionAsSheikhAsync(string sessionId, string sheikhName)
        {
            var session = await GetSessionAsync(sessionId);
            if (session == null || !session.IsActive) return null;

            var existingSheikh = session.Participants?.Values.FirstOrDefault(p => p.IsSheikh);
            if (existingSheikh != null) return existingSheikh;

            var sheikhParticipant = new MaqraaParticipant
            {
                ParticipantId = "Sheikh-" + Guid.NewGuid().ToString().Substring(0, 8),
                Name = sheikhName,
                IsSheikh = true,
                IsMuted = false,
                IsSpeaking = true,
                JoinedAt = DateTime.UtcNow
            };

            await _firebaseClient
                .Child("MaqraaSessions")
                .Child(sessionId)
                .Child("Participants")
                .Child(sheikhParticipant.ParticipantId)
                .PutAsync(sheikhParticipant);

            return sheikhParticipant;
        }

        // مغادرة المقرأة
        public async Task LeaveSessionAsync(string sessionId, string participantId)
        {
            await _firebaseClient
                .Child("MaqraaSessions")
                .Child(sessionId)
                .Child("Participants")
                .Child(participantId)
                .DeleteAsync();
        }

        // كتم أو تفعيل مايك الطالب (يستخدمها الشيخ)
        public async Task ToggleStudentMuteAsync(string sessionId, string participantId, bool isMuted)
        {
            var participant = await _firebaseClient
                .Child("MaqraaSessions")
                .Child(sessionId)
                .Child("Participants")
                .Child(participantId)
                .OnceSingleAsync<MaqraaParticipant>();

            if (participant != null)
            {
                participant.IsMuted = isMuted;
                participant.IsSpeaking = !isMuted;
                if (!isMuted) participant.IsHandRaised = false;

                await _firebaseClient
                    .Child("MaqraaSessions")
                    .Child(sessionId)
                    .Child("Participants")
                    .Child(participantId)
                    .PutAsync(participant);

                // إذا فتح الشيخ المايك للطالب، نبدأ توقيت تلاوة الطالب
                if (!isMuted && !participant.IsSheikh)
                {
                    await _firebaseClient
                        .Child("MaqraaSessions")
                        .Child(sessionId)
                        .Child("CurrentSpeakerStartTime")
                        .PutAsync(DateTime.UtcNow);
                }
            }
        }

        // رفع أو خفض يد الطالب مع حفظ الوقت لترتيب الدور
        public async Task ToggleHandRaisedAsync(string sessionId, string participantId, bool isRaised)
        {
            var participant = await _firebaseClient
                .Child("MaqraaSessions")
                .Child(sessionId)
                .Child("Participants")
                .Child(participantId)
                .OnceSingleAsync<MaqraaParticipant>();

            if (participant != null)
            {
                participant.IsHandRaised = isRaised;
                participant.HandRaisedAt = isRaised ? DateTime.UtcNow : null;

                await _firebaseClient
                    .Child("MaqraaSessions")
                    .Child(sessionId)
                    .Child("Participants")
                    .Child(participantId)
                    .PutAsync(participant);
            }
        }

        // تحديث صفحة وسورة المصحف المتزامن
        public async Task UpdateMushafStateAsync(string sessionId, int pageNumber, string surahName, string tajweedNotice = "")
        {
            await _firebaseClient
                .Child("MaqraaSessions")
                .Child(sessionId)
                .Child("CurrentPageNumber")
                .PutAsync(pageNumber);

            await _firebaseClient
                .Child("MaqraaSessions")
                .Child(sessionId)
                .Child("CurrentSurahName")
                .PutAsync(surahName);

            if (!string.IsNullOrEmpty(tajweedNotice))
            {
                await _firebaseClient
                    .Child("MaqraaSessions")
                    .Child(sessionId)
                    .Child("TajweedNotice")
                    .PutAsync(tajweedNotice);
            }
        }

        // إرسال تنبيه تجويدي مباشر من الشيخ
        public async Task SetTajweedNoticeAsync(string sessionId, string notice)
        {
            await _firebaseClient
                .Child("MaqraaSessions")
                .Child(sessionId)
                .Child("TajweedNotice")
                .PutAsync(notice);
        }

        // إرسال رسالة في شات الغرفة
        public async Task SendChatMessageAsync(string sessionId, MaqraaChatMessage message)
        {
            await _firebaseClient
                .Child("MaqraaSessions")
                .Child(sessionId)
                .Child("Messages")
                .Child(message.MessageId)
                .PutAsync(message);
        }

        // الاستماع لرسائل الشات الحية
        public IDisposable ListenToChatUpdates(string sessionId, Action<MaqraaChatMessage> onMessageReceived)
        {
            return _firebaseClient
                .Child("MaqraaSessions")
                .Child(sessionId)
                .Child("Messages")
                .AsObservable<MaqraaChatMessage>()
                .Subscribe(d =>
                {
                    if (d.Object != null && d.EventType == Firebase.Database.Streaming.FirebaseEventType.InsertOrUpdate)
                    {
                        onMessageReceived(d.Object);
                    }
                });
        }

        // قفل أو فتح شات الغرفة من قبل الشيخ
        public async Task ToggleChatEnabledAsync(string sessionId, bool isEnabled)
        {
            await _firebaseClient
                .Child("MaqraaSessions")
                .Child(sessionId)
                .Child("IsChatEnabled")
                .PutAsync(isEnabled);
        }

        // حفظ تقييم التلاوة للطالب
        public async Task SaveEvaluationAsync(MaqraaEvaluation eval)
        {
            await _firebaseClient
                .Child("MaqraaEvaluations")
                .Child(eval.StudentId)
                .Child(eval.EvaluationId)
                .PutAsync(eval);
        }

        // جلب تقييمات الطالب الشخصية
        public async Task<List<MaqraaEvaluation>> GetStudentEvaluationsAsync(string studentId)
        {
            try
            {
                var result = await _firebaseClient
                    .Child("MaqraaEvaluations")
                    .Child(studentId)
                    .OnceAsync<MaqraaEvaluation>();

                return result.Select(r => r.Object).OrderByDescending(e => e.EvaluatedAt).ToList();
            }
            catch
            {
                return new List<MaqraaEvaluation>();
            }
        }

        // إنهاء الجلسة تماماً (يستخدمها الشيخ)
        public async Task EndSessionAsync(string sessionId)
        {
            var session = await GetSessionAsync(sessionId);
            if (session != null)
            {
                session.IsActive = false;
                await _firebaseClient
                    .Child("MaqraaSessions")
                    .Child(sessionId)
                    .PutAsync(session);
            }
        }

        // بدء الجلسة المجدولة (يستخدمها الشيخ)
        public async Task<MaqraaParticipant?> StartSessionAsync(string sessionId)
        {
            var session = await GetSessionAsync(sessionId);
            if (session != null && !session.HasStarted)
            {
                session.HasStarted = true;
                var duration = session.EndTime - session.StartTime;
                session.StartTime = DateTime.UtcNow;
                session.EndTime = DateTime.UtcNow.Add(duration);

                await _firebaseClient
                    .Child("MaqraaSessions")
                    .Child(sessionId)
                    .PutAsync(session);

                return session.Participants?.Values.FirstOrDefault(p => p.IsSheikh);
            }
            return session?.Participants?.Values.FirstOrDefault(p => p.IsSheikh);
        }

        // الاستماع للتحديثات الحية لغرفة معينة
        public IDisposable ListenToSessionUpdates(string sessionId, Action<MaqraaSession> onSessionUpdated)
        {
            return _firebaseClient
                .Child("MaqraaSessions")
                .Child(sessionId)
                .AsObservable<MaqraaSession>()
                .Subscribe(d =>
                {
                    if (d.Object != null)
                    {
                        onSessionUpdated(d.Object);
                    }
                });
        }

        // الاستماع لتحديثات الأعضاء بشكل منفصل
        public IDisposable ListenToParticipantsUpdates(string sessionId, Action<MaqraaParticipant, Firebase.Database.Streaming.FirebaseEventType> onParticipantUpdated)
        {
            return _firebaseClient
                .Child("MaqraaSessions")
                .Child(sessionId)
                .Child("Participants")
                .AsObservable<MaqraaParticipant>()
                .Subscribe(d =>
                {
                    if (d.Object != null)
                    {
                        onParticipantUpdated(d.Object, d.EventType);
                    }
                });
        }

        // جلب الرقم السري الموحد للشيوخ (للسماح لهم بإنشاء مقرأة)
        public async Task<string> GetSheikhPasscodeAsync()
        {
            try
            {
                var passcode = await _firebaseClient
                    .Child("AdminSettings")
                    .Child("SheikhPasscode")
                    .OnceSingleAsync<string>();

                return string.IsNullOrEmpty(passcode) ? "12345" : passcode;
            }
            catch
            {
                return "12345";
            }
        }
    }
}
