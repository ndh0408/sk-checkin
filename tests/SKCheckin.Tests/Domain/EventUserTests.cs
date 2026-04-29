using SKCheckin.Domain.Entities;
using SKCheckin.Domain.Enums;

namespace SKCheckin.Tests.Domain;

public class EventUserTests
{
    [Fact]
    public void EventUser_DefaultRole_IsViewer()
    {
        var eu = new EventUser();
        Assert.Equal(EventRole.Viewer, eu.Role);
    }

    [Fact]
    public void EventUser_CanAssignOperatorRole()
    {
        var eu = new EventUser
        {
            EventId = Guid.NewGuid(),
            UserId = Guid.NewGuid(),
            Role = EventRole.Operator
        };

        Assert.Equal(EventRole.Operator, eu.Role);
    }

    [Fact]
    public void EventUser_CanAssignAdminRole()
    {
        var eu = new EventUser
        {
            EventId = Guid.NewGuid(),
            UserId = Guid.NewGuid(),
            Role = EventRole.Admin
        };

        Assert.Equal(EventRole.Admin, eu.Role);
    }

    [Fact]
    public void EventUser_LinksEventAndUser()
    {
        var eventId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var eu = new EventUser { EventId = eventId, UserId = userId };

        Assert.Equal(eventId, eu.EventId);
        Assert.Equal(userId, eu.UserId);
    }
}
