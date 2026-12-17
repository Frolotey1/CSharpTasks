using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Messenger.Server.Records;

public record TopUser(int UserId, string UserName, int MessageCount);