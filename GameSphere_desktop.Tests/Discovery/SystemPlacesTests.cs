using GameSphere_desktop.Discovery;

namespace GameSphere_desktop.Tests.Discovery;

public sealed class SystemPlacesTests
{
    [Theory]
    [InlineData("ext4")]
    [InlineData("btrfs")]
    [InlineData("xfs")]
    [InlineData("ntfs")]
    [InlineData("ntfs3")]
    [InlineData("fuseblk")]
    [InlineData("vfat")]
    [InlineData("exfat")]
    [InlineData("f2fs")]
    public void Disks_with_a_real_file_system_count(string type)
        => Assert.Equal(["/mnt/games"], SystemPlaces.ParseMounts($"/dev/sdb1 /mnt/games {type} rw,relatime 0 0\n"));

    [Theory]
    [InlineData("nfs")]
    [InlineData("nfs4")]
    [InlineData("cifs")]
    [InlineData("smb3")]
    [InlineData("fuse.sshfs")]
    [InlineData("fuse.rclone")]
    [InlineData("9p")]
    [InlineData("tmpfs")]
    [InlineData("proc")]
    [InlineData("overlay")]
    [InlineData("squashfs")]
    [InlineData("iso9660")]
    public void Networks_and_things_that_are_not_disks_do_not_count(string type)
        => Assert.Empty(SystemPlaces.ParseMounts($"source /mnt/games {type} rw 0 0\n"));

    [Theory]
    [InlineData("/")]
    [InlineData("/boot")]
    [InlineData("/boot/efi")]
    [InlineData("/efi")]
    [InlineData("/var")]
    [InlineData("/var/lib/docker")]
    [InlineData("/usr")]
    [InlineData("/nix")]
    [InlineData("/nix/store")]
    [InlineData("/snap")]
    [InlineData("/snap/core/1")]
    [InlineData("/home")]
    public void Disks_of_the_system_do_not_count(string path)
        => Assert.Empty(SystemPlaces.ParseMounts($"/dev/sda1 {path} ext4 rw 0 0\n"));

    [Theory]
    [InlineData("/bootleg")]
    [InlineData("/variety")]
    [InlineData("/run/media/someone/SSD")]
    [InlineData("/home/someone/Games")]
    public void Names_that_only_look_like_the_system_count(string path)
        => Assert.Equal([path], SystemPlaces.ParseMounts($"/dev/sda1 {path} ext4 rw 0 0\n"));

    [Theory]
    [InlineData(@"/mnt/My\040Games\040Disk", "/mnt/My Games Disk")]
    [InlineData(@"/mnt/a\011b", "/mnt/a\tb")]
    [InlineData(@"/mnt/a\134b", @"/mnt/a\b")]
    [InlineData(@"/mnt/a\134040b", @"/mnt/a\040b")]
    [InlineData("/mnt/Música", "/mnt/Música")]
    public void Coded_characters_are_read(string written, string path)
        => Assert.Equal([path], SystemPlaces.ParseMounts($"/dev/sdb1 {written} ntfs3 rw 0 0\n"));

    [Fact]
    public void Reads_a_whole_file_with_repeats_and_broken_lines()
    {
        const string mounts = """
            proc /proc proc rw 0 0
            /dev/sda2 / btrfs rw 0 0
            /dev/sda2 /home btrfs rw 0 0

            broken
            /dev/sdb1 /mnt/one
            /dev/sdb1 /mnt/one ext4 rw 0 0
            /dev/sdb1 /mnt/one ext4 rw 0 0
            nas:/x /mnt/nas nfs4 rw 0 0
            /dev/sdc1 /mnt/two fuseblk rw 0 0
            """;

        Assert.Equal(["/mnt/one", "/mnt/two"], SystemPlaces.ParseMounts(mounts));
        Assert.Empty(SystemPlaces.ParseMounts(""));
    }
}
