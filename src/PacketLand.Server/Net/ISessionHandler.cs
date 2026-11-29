using PacketLand.Core.Messages;

namespace PacketLand.Server.Net;

public interface ISessionHandler{
    void OnEnvelope(PlayerSession session, Envelope envelope);

    void OnDisconnected(PlayerSession session);
}