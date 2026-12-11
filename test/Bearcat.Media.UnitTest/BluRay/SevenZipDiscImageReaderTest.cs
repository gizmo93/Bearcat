using Bearcat.Media.BluRay;
using Shouldly;

namespace Bearcat.Media.UnitTest.BluRay;

public class SevenZipDiscImageReaderTest
{
    private const string ListingOutput = """

        7-Zip (z) 26.06 (arm64) : Copyright (c) 1999-2026 Igor Pavlov : 2026-06-30
         64-bit arm_v:8.5-A locale=en_US.UTF-8 Threads:12 OPEN_MAX:256

        Scanning the drive for archives:
        1 file, 46170750976 bytes (43 GiB)

        Listing archive: Movie.iso

        --
        Path = Movie.iso
        Type = Udf
        Physical Size = 46170750976
        Comment = MOVIE
        Cluster Size = 2048
        Created = 2017-02-18 12:06:20.090174
        Modified = 2017-02-18 12:06:20.090174

        ----------
        Path = BDMV
        Folder = +
        Size = 
        Packed Size = 
        Modified = 2017-02-18 12:06:20.090174
        Links = 9

        Path = BDMV/BACKUP/PLAYLIST/00021.mpls
        Folder = -
        Size = 528
        Packed Size = 528
        Modified = 2017-02-18 12:06:20.090174
        Links = 1

        Path = BDMV/PLAYLIST
        Folder = +
        Size = 
        Packed Size = 
        Modified = 2017-02-18 12:06:20.090174
        Links = 2

        Path = BDMV/PLAYLIST/00021.mpls
        Folder = -
        Size = 528
        Packed Size = 528
        Modified = 2017-02-18 12:06:20.090174
        Links = 1

        Path = BDMV\STREAM\00021.m2ts
        Folder = -
        Size = 18874245120
        Packed Size = 18874245120
        Modified = 2017-02-18 12:18:56.228423
        Links = 1

        """;

    [Test]
    public void ParseFileListing_SevenZipTechnicalListing_ReturnsFilesAfterHeaderWithNormalizedPaths()
    {
        // Act
        var files = SevenZipDiscImageReader.ParseFileListing(ListingOutput);

        // Assert
        files.ShouldBe([
            new DiscImageEntry(Path: "BDMV/BACKUP/PLAYLIST/00021.mpls", SizeBytes: 528),
            new DiscImageEntry(Path: "BDMV/PLAYLIST/00021.mpls", SizeBytes: 528),
            new DiscImageEntry(Path: "BDMV/STREAM/00021.m2ts", SizeBytes: 18874245120),
        ]);
    }
}
