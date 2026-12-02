using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Media3D;

namespace Sirius.App.Controls;

/// <summary>
/// Emblème SIRIUS construit en géométrie 3D réelle (étoile à huit branches
/// biseautée, anneau orbital et cœur stellaire) avec matière chromée et
/// éclairage directionnel animé. L'entrée se fait horizontalement de la
/// droite vers la gauche, avec rotation 3D, décélération puis stabilisation.
/// </summary>
public partial class SiriusLogo3D : UserControl
{
    private readonly TranslateTransform3D _entranceTranslate = new();
    private readonly AxisAngleRotation3D _entranceRotationY = new(new Vector3D(0, 1, 0), 0);
    private readonly AxisAngleRotation3D _entranceRotationX = new(new Vector3D(1, 0, 0), 0);
    private readonly AxisAngleRotation3D _idleRotationY = new(new Vector3D(0, 1, 0), 0);
    private readonly AxisAngleRotation3D _idleRotationX = new(new Vector3D(1, 0, 0), 0);
    private readonly AxisAngleRotation3D _ringSpin = new(new Vector3D(0, 0, 1), 0);
    private readonly ScaleTransform3D _corePulse = new(1, 1, 1);
    private DirectionalLight? _keyLight;
    private bool _sceneBuilt;

    public SiriusLogo3D()
    {
        InitializeComponent();
        Loaded += (_, _) => EnsureScene();
        SizeChanged += (_, _) => UpdateHalo();
    }

    public static readonly DependencyProperty IsCompactProperty = DependencyProperty.Register(
        nameof(IsCompact), typeof(bool), typeof(SiriusLogo3D),
        new PropertyMetadata(false, (d, _) => ((SiriusLogo3D)d).ApplyScale()));

    public static readonly DependencyProperty ReducedMotionProperty = DependencyProperty.Register(
        nameof(ReducedMotion), typeof(bool), typeof(SiriusLogo3D),
        new PropertyMetadata(false));

    public static readonly DependencyProperty AutoRotateProperty = DependencyProperty.Register(
        nameof(AutoRotate), typeof(bool), typeof(SiriusLogo3D),
        new PropertyMetadata(true));

    public bool IsCompact
    {
        get => (bool)GetValue(IsCompactProperty);
        set => SetValue(IsCompactProperty, value);
    }

    public bool ReducedMotion
    {
        get => (bool)GetValue(ReducedMotionProperty);
        set => SetValue(ReducedMotionProperty, value);
    }

    public bool AutoRotate
    {
        get => (bool)GetValue(AutoRotateProperty);
        set => SetValue(AutoRotateProperty, value);
    }

    /// <summary>Déclenché à la fin de l'animation d'entrée.</summary>
    public event EventHandler? EntranceCompleted;

    private void EnsureScene()
    {
        if (_sceneBuilt)
            return;

        _sceneBuilt = true;
        BuildScene();
        ApplyScale();
        UpdateHalo();

        if (AutoRotate)
            StartIdleMotion();
    }

    public void PlayEntrance()
    {
        EnsureScene();

        if (ReducedMotion)
        {
            _entranceTranslate.OffsetX = 0;
            _entranceRotationY.Angle = 0;
            _entranceRotationX.Angle = 0;
            Opacity = 1;
            EntranceCompleted?.Invoke(this, EventArgs.Empty);
            return;
        }

        _entranceTranslate.OffsetX = 6.4;
        _entranceRotationY.Angle = 82;
        _entranceRotationX.Angle = -22;
        Opacity = 0;

        // Déplacement horizontal droite -> gauche, avec décélération puis
        // stabilisation millimétrique autour de la position finale.
        var slide = new DoubleAnimationUsingKeyFrames
        {
            Duration = TimeSpan.FromSeconds(1.05),
            FillBehavior = FillBehavior.HoldEnd
        };
        slide.KeyFrames.Add(new EasingDoubleKeyFrame(6.4, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        slide.KeyFrames.Add(new EasingDoubleKeyFrame(1.15, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.42)),
            new QuarticEase { EasingMode = EasingMode.EaseOut }));
        slide.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.84)),
            new QuinticEase { EasingMode = EasingMode.EaseOut }));
        slide.KeyFrames.Add(new EasingDoubleKeyFrame(-0.06, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.95)),
            new SineEase { EasingMode = EasingMode.EaseInOut }));
        slide.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(1.05)),
            new SineEase { EasingMode = EasingMode.EaseOut }));
        slide.Completed += (_, _) =>
        {
            if (!ReducedMotion)
                StartIdleMotion();
            EntranceCompleted?.Invoke(this, EventArgs.Empty);
        };

        _entranceTranslate.BeginAnimation(TranslateTransform3D.OffsetXProperty, slide);

        var rotateY = new DoubleAnimation(82, 0, TimeSpan.FromSeconds(1.6))
        {
            EasingFunction = new QuinticEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.HoldEnd
        };
        _entranceRotationY.BeginAnimation(AxisAngleRotation3D.AngleProperty, rotateY);

        var rotateX = new DoubleAnimation(-22, 0, TimeSpan.FromSeconds(1.7))
        {
            EasingFunction = new QuarticEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.HoldEnd
        };
        _entranceRotationX.BeginAnimation(AxisAngleRotation3D.AngleProperty, rotateX);

        var fade = new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.45))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.HoldEnd
        };
        BeginAnimation(OpacityProperty, fade);
    }

    /// <summary>Mouvement 3D résiduel discret et reflets évolutifs après stabilisation.</summary>
    public void StartIdleMotion()
    {
        if (ReducedMotion)
        {
            _idleRotationY.Angle = 0;
            _idleRotationX.Angle = 0;
            _ringSpin.Angle = 24;
            return;
        }

        _idleRotationY.BeginAnimation(AxisAngleRotation3D.AngleProperty, new DoubleAnimation(-4.5, 4.5, TimeSpan.FromSeconds(7.5))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        });

        _idleRotationX.BeginAnimation(AxisAngleRotation3D.AngleProperty, new DoubleAnimation(-2.5, 2.5, TimeSpan.FromSeconds(10))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        });

        _ringSpin.BeginAnimation(AxisAngleRotation3D.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromSeconds(26))
        {
            RepeatBehavior = RepeatBehavior.Forever
        });

        _corePulse.BeginAnimation(ScaleTransform3D.ScaleXProperty, new DoubleAnimation(1, 1.12, TimeSpan.FromSeconds(2.8))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        });
        _corePulse.BeginAnimation(ScaleTransform3D.ScaleYProperty, new DoubleAnimation(1, 1.12, TimeSpan.FromSeconds(2.8))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        });
        _corePulse.BeginAnimation(ScaleTransform3D.ScaleZProperty, new DoubleAnimation(1, 1.12, TimeSpan.FromSeconds(2.8))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        });

        if (_keyLight is not null)
        {
            // Les reflets évoluent lentement grâce au déplacement de la lumière clé.
            var light = new Vector3DAnimation(
                new Vector3D(-0.65, -0.9, -0.6),
                new Vector3D(0.7, -0.35, -0.85),
                TimeSpan.FromSeconds(4.5))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };
            _keyLight.BeginAnimation(DirectionalLight.DirectionProperty, light);
        }
    }

    private void ApplyScale()
    {
        var scale = IsCompact ? 0.78 : 1.0;
        RootGrid.RenderTransformOrigin = new Point(0.5, 0.5);
        RootGrid.RenderTransform = new ScaleTransform(scale, scale);
    }

    private void UpdateHalo()
    {
        if (ActualWidth <= 0 || ActualHeight <= 0)
            return;

        var size = Math.Min(ActualWidth, ActualHeight) * 0.92;
        Halo.Width = size;
        Halo.Height = size;
        Halo.HorizontalAlignment = HorizontalAlignment.Center;
        Halo.VerticalAlignment = VerticalAlignment.Center;
    }

    private void BuildScene()
    {
        var star = BuildStarMesh();
        var ring = BuildTorusMesh(1.62, 0.045, 96, 10);
        var core = BuildSphereMesh(0.30, 28, 18);

        var chrome = CreateChromeMaterial();
        var polished = CreatePolishedMaterial();

        var starModel = new GeometryModel3D(star, chrome) { BackMaterial = chrome };
        var ringModel = new GeometryModel3D(ring, chrome) { BackMaterial = chrome };
        var coreModel = new GeometryModel3D(core, polished) { BackMaterial = polished };

        var starVisual = new ModelVisual3D { Content = starModel, Transform = StarIdleTransform() };
        var ringVisual = new ModelVisual3D
        {
            Content = ringModel,
            Transform = RingTransform()
        };
        var coreVisual = new ModelVisual3D
        {
            Content = coreModel,
            Transform = new Transform3DGroup
            {
                Children =
                {
                    new TranslateTransform3D(0, 0, 0.52),
                    _corePulse
                }
            }
        };

        var lights = new Model3DGroup();
        var ambient = new AmbientLight(Color.FromRgb(52, 54, 62));
        _keyLight = new DirectionalLight(Color.FromRgb(255, 255, 255), new Vector3D(-0.65, -0.9, -0.6));
        var rim = new DirectionalLight(Color.FromRgb(150, 165, 210), new Vector3D(0.8, 0.6, -0.4));
        lights.Children.Add(ambient);
        lights.Children.Add(_keyLight);
        lights.Children.Add(rim);

        var lightVisual = new ModelVisual3D { Content = lights };

        var entranceGroup = new Transform3DGroup();
        entranceGroup.Children.Add(new RotateTransform3D(_entranceRotationX));
        entranceGroup.Children.Add(new RotateTransform3D(_entranceRotationY));
        entranceGroup.Children.Add(_entranceTranslate);

        var emblem = new ModelVisual3D { Transform = entranceGroup };
        emblem.Children.Add(starVisual);
        emblem.Children.Add(ringVisual);
        emblem.Children.Add(coreVisual);

        Viewport.Children.Add(lightVisual);
        Viewport.Children.Add(emblem);

        Viewport.Camera = new PerspectiveCamera(new Point3D(0, 0, 6.4), new Vector3D(0, 0, -1), new Vector3D(0, 1, 0), 38);
    }

    private Transform3D StarIdleTransform()
    {
        var group = new Transform3DGroup();
        group.Children.Add(new RotateTransform3D(_idleRotationX));
        group.Children.Add(new RotateTransform3D(_idleRotationY));
        return group;
    }

    private Transform3D RingTransform()
    {
        var group = new Transform3DGroup();
        group.Children.Add(new TranslateTransform3D(0, 0, -0.36));
        group.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(1, 0, 0), 72)));
        group.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(0, 1, 0), 18)));
        group.Children.Add(new RotateTransform3D(_ringSpin));
        return group;
    }

    private static Material CreateChromeMaterial()
    {
        var chrome = new LinearGradientBrush
        {
            StartPoint = new Point(0.1, 0),
            EndPoint = new Point(0.9, 1)
        };
        chrome.GradientStops.Add(new GradientStop(Color.FromRgb(255, 255, 255), 0.0));
        chrome.GradientStops.Add(new GradientStop(Color.FromRgb(186, 192, 206), 0.22));
        chrome.GradientStops.Add(new GradientStop(Color.FromRgb(58, 60, 70), 0.5));
        chrome.GradientStops.Add(new GradientStop(Color.FromRgb(226, 231, 243), 0.78));
        chrome.GradientStops.Add(new GradientStop(Color.FromRgb(120, 124, 138), 1.0));

        var group = new MaterialGroup();
        group.Children.Add(new DiffuseMaterial(chrome));
        group.Children.Add(new SpecularMaterial(new SolidColorBrush(Color.FromRgb(255, 255, 255)), 78));
        group.Children.Add(new EmissiveMaterial(new SolidColorBrush(Color.FromArgb(20, 200, 210, 255))));
        return group;
    }

    private static Material CreatePolishedMaterial()
    {
        var group = new MaterialGroup();
        group.Children.Add(new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(240, 244, 255))));
        group.Children.Add(new SpecularMaterial(new SolidColorBrush(Color.FromRgb(255, 255, 255)), 120));
        group.Children.Add(new EmissiveMaterial(new SolidColorBrush(Color.FromArgb(70, 190, 205, 255))));
        return group;
    }

    // ------------------------------------------------------------------
    // Construction de la géométrie
    // ------------------------------------------------------------------

    private static MeshGeometry3D BuildStarMesh()
    {
        var mesh = new MeshGeometry3D();
        const int branches = 8;
        var vertsPerRing = branches * 2;

        double[] scales = [0.84, 1.0, 1.0, 0.84];
        double[] depths = [-0.16, -0.06, 0.06, 0.16];

        var rings = new Point3D[scales.Length][];
        for (var r = 0; r < scales.Length; r++)
        {
            var ring = new Point3D[vertsPerRing];
            for (var k = 0; k < vertsPerRing; k++)
            {
                var radius = (k % 2 == 0 ? 1.08 : 0.40) * scales[r];
                var angle = -Math.PI / 2 + k * Math.PI / branches;
                ring[k] = new Point3D(Math.Cos(angle) * radius, Math.Sin(angle) * radius, depths[r]);
            }
            rings[r] = ring;
        }

        // Flancs biseautés.
        for (var r = 0; r < rings.Length - 1; r++)
        {
            for (var k = 0; k < vertsPerRing; k++)
            {
                var next = (k + 1) % vertsPerRing;
                var a = rings[r][k];
                var b = rings[r][next];
                var c = rings[r + 1][next];
                var d = rings[r + 1][k];
                AddQuad(mesh, a, b, c, d);
            }
        }

        // Faces avant et arrière.
        AddFan(mesh, new Point3D(0, 0, 0.16), rings[^1], true);
        AddFan(mesh, new Point3D(0, 0, -0.16), rings[0], false);

        return mesh;
    }

    private static void AddFan(MeshGeometry3D mesh, Point3D center, Point3D[] ring, bool front)
    {
        var count = ring.Length;
        for (var k = 0; k < count; k++)
        {
            var next = (k + 1) % count;
            if (front)
                AddTriangle(mesh, center, ring[k], ring[next],
                    new Point(0.5, 0.5), Project(ring[k]), Project(ring[next]));
            else
                AddTriangle(mesh, center, ring[next], ring[k],
                    new Point(0.5, 0.5), Project(ring[next]), Project(ring[k]));
        }
    }

    private static Point Project(Point3D p)
        => new((p.X + 1.2) / 2.4, (1.2 - p.Y) / 2.4);

    private static MeshGeometry3D BuildTorusMesh(double majorRadius, double minorRadius, int majorSegments, int minorSegments)
    {
        var mesh = new MeshGeometry3D();
        var positions = new Point3D[majorSegments + 1, minorSegments + 1];
        var normals = new Vector3D[majorSegments + 1, minorSegments + 1];
        var uvs = new Point[majorSegments + 1, minorSegments + 1];

        for (var i = 0; i <= majorSegments; i++)
        {
            var u = i / (double)majorSegments;
            var theta = u * Math.PI * 2;
            for (var j = 0; j <= minorSegments; j++)
            {
                var v = j / (double)minorSegments;
                var phi = v * Math.PI * 2;

                var x = (majorRadius + minorRadius * Math.Cos(phi)) * Math.Cos(theta);
                var y = (majorRadius + minorRadius * Math.Cos(phi)) * Math.Sin(theta);
                var z = minorRadius * Math.Sin(phi);

                positions[i, j] = new Point3D(x, y, z);
                normals[i, j] = new Vector3D(Math.Cos(phi) * Math.Cos(theta), Math.Cos(phi) * Math.Sin(theta), Math.Sin(phi));
                uvs[i, j] = new Point(u, v);
            }
        }

        for (var i = 0; i < majorSegments; i++)
        {
            for (var j = 0; j < minorSegments; j++)
            {
                var p0 = positions[i, j];
                var p1 = positions[i + 1, j];
                var p2 = positions[i + 1, j + 1];
                var p3 = positions[i, j + 1];

                var n0 = normals[i, j];
                var n1 = normals[i + 1, j];
                var n2 = normals[i + 1, j + 1];
                var n3 = normals[i, j + 1];

                var uv0 = uvs[i, j];
                var uv1 = uvs[i + 1, j];
                var uv2 = uvs[i + 1, j + 1];
                var uv3 = uvs[i, j + 1];

                AddSmoothTriangle(mesh, p0, p1, p2, n0, n1, n2, uv0, uv1, uv2);
                AddSmoothTriangle(mesh, p0, p2, p3, n0, n2, n3, uv0, uv2, uv3);
            }
        }

        return mesh;
    }

    private static MeshGeometry3D BuildSphereMesh(double radius, int segments, int rings)
    {
        var mesh = new MeshGeometry3D();
        var positions = new Point3D[rings + 1, segments + 1];
        var normals = new Vector3D[rings + 1, segments + 1];
        var uvs = new Point[rings + 1, segments + 1];

        for (var i = 0; i <= rings; i++)
        {
            var phi = Math.PI * i / rings;
            var y = radius * Math.Cos(phi);
            var ringRadius = radius * Math.Sin(phi);

            for (var j = 0; j <= segments; j++)
            {
                var theta = Math.PI * 2 * j / segments;
                var x = ringRadius * Math.Cos(theta);
                var z = ringRadius * Math.Sin(theta);
                positions[i, j] = new Point3D(x, y, z);
                normals[i, j] = new Vector3D(x / radius, y / radius, z / radius);
                uvs[i, j] = new Point(j / (double)segments, i / (double)rings);
            }
        }

        for (var i = 0; i < rings; i++)
        {
            for (var j = 0; j < segments; j++)
            {
                AddSmoothTriangle(mesh,
                    positions[i, j], positions[i + 1, j], positions[i + 1, j + 1],
                    normals[i, j], normals[i + 1, j], normals[i + 1, j + 1],
                    uvs[i, j], uvs[i + 1, j], uvs[i + 1, j + 1]);

                AddSmoothTriangle(mesh,
                    positions[i, j], positions[i + 1, j + 1], positions[i, j + 1],
                    normals[i, j], normals[i + 1, j + 1], normals[i, j + 1],
                    uvs[i, j], uvs[i + 1, j + 1], uvs[i, j + 1]);
            }
        }

        return mesh;
    }

    private static void AddQuad(MeshGeometry3D mesh, Point3D a, Point3D b, Point3D c, Point3D d)
    {
        var uvA = new Point(0, 0);
        var uvB = new Point(1, 0);
        var uvC = new Point(1, 1);
        var uvD = new Point(0, 1);
        AddTriangle(mesh, a, b, c, uvA, uvB, uvC);
        AddTriangle(mesh, a, c, d, uvA, uvC, uvD);
    }

    private static void AddTriangle(MeshGeometry3D mesh, Point3D a, Point3D b, Point3D c, Point uvA, Point uvB, Point uvC)
    {
        var normal = Vector3D.CrossProduct(b - a, c - a);
        if (normal.LengthSquared < 1e-9)
            return;
        normal.Normalize();

        var normals = mesh.Normals ?? new Vector3DCollection();
        mesh.Normals = normals;
        var uvs = mesh.TextureCoordinates ?? new PointCollection();
        mesh.TextureCoordinates = uvs;

        var start = mesh.Positions.Count;
        mesh.Positions.Add(a);
        mesh.Positions.Add(b);
        mesh.Positions.Add(c);
        normals.Add(normal);
        normals.Add(normal);
        normals.Add(normal);
        uvs.Add(uvA);
        uvs.Add(uvB);
        uvs.Add(uvC);
        mesh.TriangleIndices.Add(start);
        mesh.TriangleIndices.Add(start + 1);
        mesh.TriangleIndices.Add(start + 2);
    }

    private static void AddSmoothTriangle(
        MeshGeometry3D mesh,
        Point3D a, Point3D b, Point3D c,
        Vector3D na, Vector3D nb, Vector3D nc,
        Point uvA, Point uvB, Point uvC)
    {
        var normals = mesh.Normals ?? new Vector3DCollection();
        mesh.Normals = normals;
        var uvs = mesh.TextureCoordinates ?? new PointCollection();
        mesh.TextureCoordinates = uvs;

        var start = mesh.Positions.Count;
        mesh.Positions.Add(a);
        mesh.Positions.Add(b);
        mesh.Positions.Add(c);
        normals.Add(na);
        normals.Add(nb);
        normals.Add(nc);
        uvs.Add(uvA);
        uvs.Add(uvB);
        uvs.Add(uvC);
        mesh.TriangleIndices.Add(start);
        mesh.TriangleIndices.Add(start + 1);
        mesh.TriangleIndices.Add(start + 2);
    }
}