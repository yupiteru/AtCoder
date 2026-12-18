use strict;
use warnings;
use Win32::Clipboard;
use Encode qw/encode decode/;

my %library;
my %classToFilename;
my %filenameToUsedLib;

my @folders = ("lib");
while(@folders > 0) {
  my $dir = pop @folders;
  opendir my $dh, $dir or die;
  while(my $libfile = readdir $dh) {
    my $path = "$dir\\$libfile";
    if($libfile eq "." or $libfile eq "..") {
      next;
    }
    elsif(-d $path) {
      push @folders, $path;
    }
    elsif($libfile =~ /\.cs$/) {
      open my $libfh, "<$path";
      my $libstr = "";
      my $copyStarted = 0;
      while(my $line = decode('UTF-8', <$libfh>)) {
        if($copyStarted == 1) {
          if($line =~ m|////end|) {
            last;
          }
          if($line =~ /(class|struct) LIB_([A-Za-z0-9_]+)/) {
            $classToFilename{$2} = $path;
          }
          while($line =~ /LIB_([A-Za-z0-9_]+)/g) {
            ${$filenameToUsedLib{$path}}[@{$filenameToUsedLib{$path}}] = $1;
          }
          while($line =~ /To(HashSet|Dictionary)/g) { # ToHashSet と ToDictionary は特殊化
            ${$filenameToUsedLib{$path}}[@{$filenameToUsedLib{$path}}] = $1;
          }
          $libstr .= $line;
        }elsif($line =~ m|////start|) {
          $copyStarted = 1;
        }
      }
      close $libfh;
      $library{$path} = $libstr;
    }
  }
  closedir $dh;
}

@folders = ("lib_withAI");
while(@folders > 0) {
  my $dir = pop @folders;
  opendir my $dh, $dir or die;
  while(my $libfile = readdir $dh) {
    my $path = "$dir\\$libfile";
    if($libfile eq "." or $libfile eq "..") {
      next;
    }
    elsif(-d $path) {
      push @folders, $path;
    }
    elsif($libfile =~ /\.cs$/) {
      open my $libfh, "<$path";
      my $libstr = "";
      my $copyStarted = 0;
      while(my $line = decode('UTF-8', <$libfh>)) {
        if($copyStarted == 1) {
          if($line =~ m|////end|) {
            last;
          }
          if($line =~ /(class|struct) LIB_([A-Za-z0-9_]+)/) {
            $classToFilename{$2} = $path;
          }
          while($line =~ /LIB_([A-Za-z0-9_]+)/g) {
            ${$filenameToUsedLib{$path}}[@{$filenameToUsedLib{$path}}] = $1;
          }
          while($line =~ /To(HashSet|Dictionary)/g) { # ToHashSet と ToDictionary は特殊化
            ${$filenameToUsedLib{$path}}[@{$filenameToUsedLib{$path}}] = $1;
          }
          $libstr .= $line;
        }elsif($line =~ m|////start|) {
          $copyStarted = 1;
        }
      }
      close $libfh;
      $library{$path} = $libstr;
    }
  }
  closedir $dh;
}

my $filename = $ARGV[0];
open my $fh, "<$filename";
my $str = "";
my %usedLib;
while(my $line = decode('UTF-8', <$fh>)) {
  $str .= $line;
  while($line =~ /LIB_([A-Za-z0-9_]+)/g) {
    my $libFileName = $classToFilename{$1};
    $usedLib{$libFileName} = 1;
  }
  while($line =~ /To(HashSet|Dictionary)/g) { # ToHashSet と ToDictionary は特殊化
    my $libFileName = $classToFilename{$1};
    $usedLib{$libFileName} = 1;
  }
}
close $fh;

my $changed = 1;
while($changed == 1) {
  $changed = 0;
  foreach my $item (keys(%usedLib)) {
    foreach my $item2 (@{$filenameToUsedLib{$item}}) {
      if(! defined $usedLib{$classToFilename{$item2}}) {
        $changed = 1;
        $usedLib{$classToFilename{$item2}} = 1;
      }
    }
  }
}

foreach my $namespace ("Library", "LibraryWithAI") {
  my $other = $namespace eq "Library" ? "LibraryWithAI" : "Library";
  $str .= "\r\nnamespace $namespace {\r\n    using $other;\r\n";
  foreach my $item (sort keys(%usedLib)) {
    my $source = $item =~ m{^lib_withAI[\\/]} ? "LibraryWithAI" : "Library";
    $str .= $library{$item} if $source eq $namespace;
  }
  $str .= "}\r\n";
}

Win32::Clipboard()->Set(encode('Shift_JIS', $str));

