using System;
using System.Drawing;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Linq;

partial class PhotoPad
{
    // All visible controls share geometry, pointer handling and accessibility.
    readonly Dictionary<Rectangle, string> descriptions = new Dictionary<Rectangle, string>();
    readonly List<Rectangle> order = new List<Rectangle>();
    Rectangle pressed, hover, keyboard;
    string pressedLabel, keyLabel;
    Shot pressedPhoto;
    Point? pointer;
    bool modalTargets;
    Bitmap brand;
    Font logoFont, iconFont, faceHeading;
    void ClearTargets()
    {
        hits.Clear();
        descriptions.Clear();
        order.Clear();
        modalTargets = confirm != null;
    }

    void Target(Rectangle bounds, string name, Action click)
    {
        if (click == null || bounds.Width <= 0 || bounds.Height <= 0)
            return;
        if (!hits.ContainsKey(bounds))
            order.Add(bounds);
        hits[bounds] = click;
        descriptions[bounds] = name;
    }

    Rectangle TargetAt(Point p)
    {
        if (modalTargets != (confirm != null))
            return Rectangle.Empty;
        foreach (var r in order)
            if (r.Contains(p))
                return r;
        return Rectangle.Empty;
    }

    bool CurrentTarget(Rectangle r, string name)
    {
        string now;
        return modalTargets == (confirm != null) && descriptions.TryGetValue(r, out now) && now == name;
    }

    void ClearPress()
    {
        if (pressed.IsEmpty)
            return;
        pressed = Rectangle.Empty;
        pressedPhoto = null;
        pressedLabel = null;
        Invalidate();
    }

    void ClearPointer()
    {
        pointer = null;
        hover = keyboard = Rectangle.Empty;
        ClearPress();
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        pointer = null;
        hover = Rectangle.Empty;
        Invalidate();
    }

    void TrackTarget(Point p)
    {
        pointer = p;
        var r = TargetAt(p);
        Cursor = (!r.IsEmpty || seekRect.Contains(p)) ? Cursors.Hand : Cursors.Default;
        if (hover != r)
        {
            hover = r;
            Invalidate();
        }
    }

    bool PressTarget(Point p)
    {
        keyboard = Rectangle.Empty;
        TrackTarget(p);
        if (hover.IsEmpty)
            return false;
        pressed = hover;
        pressedLabel = descriptions[pressed];
        pressedPhoto = current;
        Capture = true;
        Invalidate();
        return true;
    }

    bool ReleaseTarget(Point p)
    {
        if (pressed.IsEmpty)
            return false;
        var r = pressed;
        Action act = null;
        if (r.Contains(p) && current == pressedPhoto && CurrentTarget(r, pressedLabel))
            act = hits[r];
        ClearPress();
        Capture = false;
        if (act != null)
            act();
        return true;
    }

    void Highlight()
    {
        hover = pointer.HasValue ? TargetAt(pointer.Value) : Rectangle.Empty;
        if (!hover.IsEmpty && seekIndex < 0)
            Round(hover, Color.FromArgb(pressed == hover ? 53 : 21, 255, 255, 255));
        if (!CurrentTarget(keyboard, keyLabel))
        {
            keyboard = Rectangle.Empty;
            return;
        }

        Outline(Rectangle.Inflate(keyboard, -1, -1), Color.FromArgb(210, 231, 255), Math.Max(1, U(2)));
    }

    void FocusTarget(Rectangle r)
    {
        keyboard = r;
        keyLabel = descriptions[r];
        Invalidate();
        if (IsHandleCreated)
            AccessibilityNotifyClients(AccessibleEvents.Focus, order.IndexOf(r) + 1);
    }

    bool HandleTabKey(Keys k)
    {
        if (k == Keys.Tab || k == (Keys.Shift | Keys.Tab))
        {
            if (modalTargets != (confirm != null))
                Refresh();
            if (order.Count == 0)
                return false;
            int index = order.IndexOf(keyboard);
            bool reverse = k != Keys.Tab;
            if (index < 0)
                index = reverse ? order.Count - 1 : 0;
            else
                index = (index + order.Count + (reverse ? -1 : 1)) % order.Count;
            FocusTarget(order[index]);
            return true;
        }

        if (!keyboard.IsEmpty && (k == Keys.Space || k == Keys.Enter))
        {
            var r = keyboard;
            keyboard = Rectangle.Empty;
            Invalidate();
            if (CurrentTarget(r, keyLabel))
                hits[r]();
            return true;
        }

        if (!keyboard.IsEmpty)
        {
            keyboard = Rectangle.Empty;
            Invalidate();
            if (k == Keys.Escape && confirm == null)
                return true;
        }

        return false;
    }

    protected override AccessibleObject CreateAccessibilityInstance()
    {
        return new SurfaceView(this);
    }

    class SurfaceView : ControlAccessibleObject
    {
        readonly PhotoPad app;
        public SurfaceView(PhotoPad p) : base(p)
        {
            app = p;
        }

        public override int GetChildCount()
        {
            return app.order == null ? 0 : app.order.Count;
        }

        public override AccessibleObject GetChild(int index)
        {
            if (index < 0 || index >= GetChildCount())
                return null;
            var r = app.order[index];
            return new SurfaceControl(app, r, app.descriptions[r]);
        }

        public override AccessibleObject GetFocused()
        {
            return GetChild(app.order.IndexOf(app.keyboard));
        }
    }

    class SurfaceControl : AccessibleObject
    {
        readonly PhotoPad app;
        readonly Rectangle box;
        readonly string title;
        public SurfaceControl(PhotoPad p, Rectangle b, string name)
        {
            app = p;
            box = b;
            title = name;
        }

        public override AccessibleObject Parent
        {
            get
            {
                return app.AccessibilityObject;
            }
        }

        public override string Name
        {
            get
            {
                return title;
            }

            set
            {
            }
        }

        public override AccessibleRole Role
        {
            get
            {
                return AccessibleRole.PushButton;
            }
        }

        public override Rectangle Bounds
        {
            get
            {
                return app.RectangleToScreen(box);
            }
        }

        public override AccessibleStates State
        {
            get
            {
                return !app.CurrentTarget(box, title) || !app.Enabled ? AccessibleStates.Unavailable : AccessibleStates.Focusable | (box == app.keyboard ? AccessibleStates.Focused : AccessibleStates.None);
            }
        }

        public override string DefaultAction
        {
            get
            {
                return "Aktifkan";
            }
        }

        public override void DoDefaultAction()
        {
            if (app.IsDisposed || !app.IsHandleCreated)
                return;
            app.BeginInvoke(new Action(() =>
            {
                if (!app.IsDisposed && app.Enabled && app.CurrentTarget(box, title))
                    app.hits[box]();
            }));
        }
    }

    void DisposeGraphics()
    {
        foreach (var font in new[]
        {
            normal,
            bold,
            large,
            keyFont,
            uiFont,
            actionFont,
            logoFont,
            iconFont,
            faceHeading,
            infoFont,
            fileFont,
            commentFont
        }

        )
            if (font != null)
                font.Dispose();
        if (brand != null)
            brand.Dispose();
    }
}
