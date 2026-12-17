using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Messenger.Server.Records;

public record MessageView(int Id, string Sender, string Text, DateTime CreatedAt);
