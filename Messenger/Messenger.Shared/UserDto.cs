using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace Messenger.Shared;

public class UserDto
{
    public int Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public bool IsOnline { get; set; }

    [JsonIgnore]
    public string PasswordHash { get; set; } = string.Empty;
}
