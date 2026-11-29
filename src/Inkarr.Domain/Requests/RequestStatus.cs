namespace Inkarr.Domain.Requests;

public enum RequestStatus
{
    Pending = 0,
    Searching = 1,
    Downloading = 2,
    Processing = 3,
    Available = 4,
    Declined = 5,
    NotFound = 6,
    Failed = 7,
}
