using PacketLand.Core.Messages;
using PacketLand.Core.Model;

namespace PacketLand.Server.Net;

public sealed record PendingIntent(PlayerSession Session, RoleType Role, Envelope Envelope);