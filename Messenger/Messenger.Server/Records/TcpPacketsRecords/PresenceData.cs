using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Messenger.Server.Records.TcpPacketsRecords;

public record PresenceData(int UserId, string UserName, bool IsOnline);