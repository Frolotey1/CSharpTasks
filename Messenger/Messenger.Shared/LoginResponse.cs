using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Messenger.Shared;

public class LoginResponse(string token, UserDto user)
{
    public string Token { get; set; } = token;
    public UserDto User { get; set; } = user;
}
