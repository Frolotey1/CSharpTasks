using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Messenger.Shared;

public class ErrorDto(string error)
{
    public string Error { get; set; } = error;
}
