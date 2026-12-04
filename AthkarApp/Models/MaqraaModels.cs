using System;
using System.Collections.Generic;

namespace AthkarApp.Models
{
    public class MaqraaSession
    {
        public string SessionId { get; set; } = string.Empty;
        public string SheikhName { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
        public int MaxStudents { get; set; }
        public int CurrentStudentsCount { get; set; }
        public DateTime StartTime { get; set; }
        public DateTime EndTime { get; set; }
        public bool IsActive { get; set; }
        public bool HasStarted { get; set; }

        // المصحف المتزامن
        public int CurrentPageNumber { get; set; } = 1;
        public string CurrentSurahName { get; set; } = "الفاتحة";
        public string TajweedNotice { get; set; } = string.Empty; // تنبيه تجويدي مباشر من الشيخ

        // إدارة الدور والوقت
        public int MaxRecitationMinutes { get; set; } = 5;
        public DateTime? CurrentSpeakerStartTime { get; set; }

        // الشات والمحادثة
        public bool IsChatEnabled { get; set; } = true;
        public Dictionary<string, MaqraaChatMessage> Messages { get; set; } = new Dictionary<string, MaqraaChatMessage>();

        // المشاركون
        public Dictionary<string, MaqraaParticipant> Participants { get; set; } = new Dictionary<string, MaqraaParticipant>();
    }

    public class MaqraaParticipant
    {
        public string ParticipantId { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public bool IsSheikh { get; set; }
        public bool IsMuted { get; set; } = true;
        public bool IsSpeaking { get; set; }
        public bool IsHandRaised { get; set; }
        public DateTime? HandRaisedAt { get; set; } // وقت رفع اليد لحساب أسبقية الدور
        public int QueueOrder { get; set; } // رقم الدور في الطابور
        public DateTime JoinedAt { get; set; }
    }

    public class MaqraaChatMessage
    {
        public string MessageId { get; set; } = Guid.NewGuid().ToString("N");
        public string SenderId { get; set; } = string.Empty;
        public string SenderName { get; set; } = string.Empty;
        public string Text { get; set; } = string.Empty;
        public DateTime Timestamp { get; set; } = DateTime.UtcNow;
        public bool IsSheikh { get; set; }
    }

    public class MaqraaEvaluation
    {
        public string EvaluationId { get; set; } = Guid.NewGuid().ToString("N");
        public string SessionId { get; set; } = string.Empty;
        public string StudentId { get; set; } = string.Empty;
        public string StudentName { get; set; } = string.Empty;
        public string SheikhName { get; set; } = string.Empty;
        public string SurahName { get; set; } = string.Empty;
        public int PageNumber { get; set; }
        public string Rating { get; set; } = "متقن ⭐⭐⭐"; // متقن / جيد جداً / يحتاج مراجعة
        public string TajweedNotes { get; set; } = string.Empty;
        public DateTime EvaluatedAt { get; set; } = DateTime.UtcNow;
    }
}
