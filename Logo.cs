// 格格坞品牌标识：白鸽衔橄榄枝（新 logo），由 _test/make_logo.py 从 logo_original.png 生成。
// 旧版橙色圆底「格」字 logo 已保留：DesktopGrids.cs 的 Ui.AppIconBitmapOrange、makeico_orange.cs、app_orange.ico。
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

static class BrandLogo
{
    static readonly int[] Sizes = new int[] { 16, 24, 32, 48, 64, 128, 256 };
    static readonly string[] Data = new string[]
    {
        // 16px
            "iVBORw0KGgoAAAANSUhEUgAAABAAAAAQCAYAAAAf8/9hAAADPklEQVR4nKWTa0xURxiG3zlnzjkrRmJFWiPRZbVGV8PFCrQSDeoPU2O1wXirqa" +
            "b2EhNJvKC2lFhXbG2Wtpo00Tb6R2viJYFoEcVAgGKaFatGqSigLMseULPsLgvKwl7OmTPmrMUYfzXx+zGZ+TLPN9/MvC/Bf+FwOISysjLDnH9W" +
            "XDwFiOeLlM4110zX7wDytZOHD/e+vpe8mij6sSSFjbDySamphelTrRPeSU0F5xx9gQDU3p6QLxC4QCxCye97y4MvizgcDsEssrW0OH/nD/u6rr" +
            "ga+JOQj4/oERYxInqUR3Vz7hv08yuuRr7r4P7Obd+V5I4eTMwhpsTeiunSzdUfr7TlZWZr4cgwjWsaEQUBbo+K6poGbN64hlvT0vQGl0uqbWzo" +
            "VqiWq8SUAXrL14zJ4+2HUiZxW3NLnUFFQSJcwLvT0vGg04OzFdXQGUPzjdvkz7466d/Wdr5oUZ7tn9s3fjrudH5BNm3ZkjZ+cvJDb6Q2yWyL+2" +
            "ciHh6DD5cW4N79B5hus6LLo4IZBvI/mIeWu23YsGYlr22qD6sPvXbKZSy2z7AnDXZ0YCCmQhQlzJmZjupLtZBkCyyKgo+WLcGC+TkIBENobLqG" +
            "97Lm8K4ezzivqhZQqiiZtqlWbFx7jl2sqxLbWp+g6MtPUVVTj/DwCDZ9sgqUitA0DX+cOY+8nCwQgfC3J6aAynI2TbTNDVBRxMKcArg7KqFYFK" +
            "xdtXxUIohEojhTcRGPHvuwZ/tXiRwhCQVA0OPxFn8wBKYzQimFzx9EZ5f3JVz/lwsHfz4KURRRfuBrGIYBgxmkLxCEyQokxq+6PZ6hp0NDxGJR" +
            "eOGKpfj1txNo+vs6+kODkGUZg0+fQZYkBPoHQCnlz8JhYjImK5w6duxxX8Bf0drRTsZakvTsDDt2FH0OT3cvTp6uhFftxZFDZZBlCXsP/AIYRL" +
            "/b3kZMxmTJ60LKzcjShqMjlDFGzHa/Lz+SuIr5oJmzZxm572cIlVXV3RbphZASMnaWOvuZpq07f+myu/G6S4rGYkSRFSM5eRz7dvdWljM3g68u" +
            "XIYZdqtw4XKNm2naepP5X2YywzSTt0dNmElMEr85WursH2Ve/MUb2Pk5lr6+jK/WT8gAAAAASUVORK5CYII=",
        // 24px
            "iVBORw0KGgoAAAANSUhEUgAAABgAAAAYCAYAAADgdz34AAAFwElEQVR4nK1WeUxURxj/vWMP9gJZUUo8Mf6h1YJVsXjEGnuojbZoFWu86t2qMY" +
            "qoUdvHxqptFeuRWqnaRtt4EI+iUWvaKLUa8Qa1WxQEEUEUgXXZfbvLO6aZwUU8mjZNv2Sy82a+7zff/OY7FnixcJIkic0XZkiSZfT8qdF00Hnz" +
            "vce63AuBnl0ghHAcxxE6n5WW1ko3YKwoCv3tVmsvk8lko+uhUMhX7/dfVFXtNK9gz5bMzAfP2oblKS8lSeI5jtOzsrIMV8qKljijo+cmdO8W07" +
            "ljPKIcDlgtjY77ZTnG4/V2LCotGV1w7fryWUsXburRvvPnHMcpFMPlcunPXYVu0N90KT1urrT09O6jP5G7DytJQJUVWQuo3lC9Vid7dDro3K/K" +
            "qqz4FapDdakNtW2O9YQiuuBy6WmS1EoT1Aujho9o1/uVBDXUEBIUVWU6HMexQUXXnzhoEEViMpq0C1cLxP2HD90RNLF3psv1IIzJgRBOysiglm" +
            "KNFsxNHZWS3LNbd9UXlEWBExq9eAz8mGf2HQiGQIiOCLMZmq4hyu5Qz+Xni3v3HzjrFMyvA1BdGRmElzIyBMpZZcCT3r9fcnJSYg9FDgZFkReb" +
            "wAhpfDdN19l3cUkZ5i9egS/WZSEYDEEURHh9PrFtbJxKMSgWxaTY1DVufFpaTNtWUYWzp06NlAN+7tTFE9wbfYfAYXMgGArBZDQ23eR22V18un" +
            "I9Jo1Lwdnz+Vi68CN24LYde+H3BzBxXAo5lXfac7uy5uXdG9ZX0SgiRl4Z92piQgtFCamLN34oaoIXR/K+R6+2qaip9sNht2LurElwFxYjc9M2" +
            "LJgzBU5nC+zcfRCbt/6Iwpu3MHn8+zjx21n4fDKhWPcf/poKYD0LU4NoGNA5Pp64i908Badvr3EyLly5DAsfAbdHhsNuw43iUowYNhjuG8UMLC" +
            "rSAZvVglXSQrhv3MKd8gosmDONVNy/R4wGYz92wJT0dLvdZu1ltVi4xC6J6HTuNdx6mMcoMZvMIArw7vA3kHPkJFrHOHH0eC4sEWZMmzgGPXt0" +
            "g8FgYLruwiJER0fBbDLwkXY7Z7Pakii2WFtVZYxr3dUaaXfAKIpYMn0V9h3bhbr6atwv5TF/7hSWZIU3yxgVbw8ewOgIi6KqIDpBIBCEM7oFNE" +
            "2DJSICZpPJWlt1y/hUJrPUFgV8MHwCm69auxk8OBb38z6eDI/Hiw7t27Co0jSd6dK9T1Z8xahKmzftubDmo2NjG4KhkN8vy+B5nhmrmooH1dUQ" +
            "BAEOh50ZUL7D4PSbglPvrxS4UX63ElMnjmGe0z05EKDR56fY/Hdr1tT7/L7zj+q9RBQNOj1b4AW0dDpRW+dBecU9ZqSqWlM+KIoCv1/GomWrkX" +
            "PkF8yeMQEvxcaA6DqMRpNOsSgmxWY1Q1GV34tKSjiWp4RAJ4TdJqF7F3z97Q9N1IWFhubMecvRKb49Vmeko39yr2a0EEKxKCajiFIW0sQ9l/ML" +
            "6uoePeJpbaGq9KDUke/AYbNh+Yp1LJnC9Iwfm4IeCV1RU+vB9p3Z+PNGcaMTgkAoBsWimOw5aLNwuVzq9EXzlg0eNOizlCFDlXqfz9C8uB08fB" +
            "yX8v9guUCjZEzKMOZ9WXkF8q+6cfJUHt4aPACj3xumHDh21HAiN3f51i83rKTYLyh2I5P7JCaqXr9PBAGjKiz0Tc5dLMCBnJ+xcY2EiAgziopL" +
            "8c32XXhzUD+9XYc4fs++/XktxYiB4WL3j+W6QVE4+iaiIDTdaNOWHSgrr2S1nkZSm7hYMnToQG7foZw7om54plw3azi0AtKmEYQhu2+fpH4Dkp" +
            "LgjIpSaSNUVZWNxn5AyJbtu7jWMU5itVl4uUFGwfVrZ4x6Q2rmirUVzbvaUz05vPEvWiY8Xi+KSktQcO16dU1tLWuZM2fOfK5l/uem7/X5Lqmq" +
            "dkYP6Nl3q2qrjmfv1F/U9P9O/re/LX8BG8YmKdsnJJsAAAAASUVORK5CYII=",
        // 32px
            "iVBORw0KGgoAAAANSUhEUgAAACAAAAAgCAYAAABzenr0AAAIF0lEQVR4nM2XC1CU1xXH/99jd9mC8n7IKoKCD0yND2jEcWraRI1OVDTdjU3saD" +
            "PGZ5tJIhqNE4EatT4S+1ATdbRJ7BiFFokaFDUqjREMiiY1WCWNivKGhRWWb1/fdzvnLt+GVk2ZOJ3pnbn77e537vmde+6559wL9KBZ86ySNS9P" +
            "6omsXz5PojE9kZW/6yVjTMjJyRFybbkqkI8Fr79u8Xqd6aIgjDQaTemSJPHxqqr6PB53ucbYJYMhuHyHzVZD/2dnZ4s5OTlMEAT2IIbwXbPIt9" +
            "lU+j5/RdZEg0GaHRYamjk4JblXXGwsosIjYDYHcVlFcaG51Y76hgZcq/q6vc3hKPR61T/v/O3m4/+pq0cGWLsGLMleFs808a2BiYmzMtLTkBBv" +
            "QXhoqCrLMlNVVWDMPzFBECBJEvP5fEKrwyFV19agtPwC/nnz5n5B1JZuy91U+yAjhHvgVquUn5+vLnlj+SSz2fynpydN6jNiaKpmMpmY2+MRA2" +
            "BBCAzmZjAWMMRkNGput1u4fLVSPFJcXKcoyi+3rdlYrOt+oAF5eXmSzWZTF6/KejE6OmbnrMxMDOif4HN2KrKmaRxA/X6NjNI9Qk0URQT/wOz7" +
            "5la1vL+wEE1NjfO3r928S2fcY4BVd/vK5ROi4qKOPzdjppoQbxE6lE5REsX7QrvD72eYqmkIDjJr1bU17MPCg1JzffPEbes3nui+HCKXzM4W82" +
            "02bWH20pigYPPeWdMzmSUuTrjb2fFf4bpn7K1t+PRcOTo7lW+NAuB0KWKCxSI8Oy2TkW5iEIuYAQOslZUky5gHW6dNfio2Pi5Oc7ndokGS4VN9" +
            "XBnNhnp3N9NvcnVdfSPWbNiKE6fOouBwMZfxqSp/p6kqqu/UikkJ/TTSTQxidTEh6+54YdmvfzIoJdk6fOhQVVVVqe2uA71CgmGQjWBgkATxnv" +
            "Um7zjutiNn/R/wi1mZGJCUgPyCj7lHDLKMz8ou4nDRJ3C53VjwwnPSo6mpannyQCux9mz642liy43btvktkQzzM9LSKbzZmq2rcaP5IowGI0YM" +
            "GI+5MxeiqPgM3G4Ppkx6HKG9e3HI7Zo6rNu0HRN/Og7jMtKwdccHiI6OhL3Vgb0fFvD3i+bNxucXvsCVymsY9egjbMzoNHa96uv5AE4TWywpKf" +
            "Etzs6Ki4qImJoQH48me6NU7SiDJrXDpbWgrOojZK/dwmdqMMjIXvs7eH0+1Dc2Y/WaLZg7+xk8M/0pNDXbUVvfiE9On8OGLe8iJjoKm95ciYFJ" +
            "CTh/4TLSRg2H2+OW+lssIBYxic1TacddJeNHI9KCw0JD1YorFZIkS/B6ujaJKsFkMiCxf1+UlX2OxAQLik/+DVevVmHO8zMRFxuN1W9uwc3qGi" +
            "T174ufzZiMx9JGICI8FF6vF+vfegdDBg3k77xerxAeFqYOGTQo+GRJSQaAg3xhDZI0ytKnD1/dsaMzMD1jMaBRLWEQZYFyDGpq6lBUVIjhwwai" +
            "8MgJSLKMTsWFFas3wmQyYtWyxchd9TImTxjP4T6fCpfbw5cqLLQXjxmNMciyxPrExXImX3r6CDKbR0WGR0AURB4PT2ZMQnK/IXgnfz1GD81A4y" +
            "0RGY+Ngm3mMRgMBhw9eQ5//+oayiu+xLw5z+KJx8f+W3ASVJYlHsQDEhPg7FQCSUxTNYFYxAwYAEE0moOC+Ex5BBsMSElKxtvLd/PXm36/CwbZ" +
            "AFn2ixP0VMk5jBubjh+mDua5QM9+uiENTS34+NgpVF6tQs6ql/l/ouD3JrGI+a0B90swzL/nXS43HxgbGxXIdoNTBvCuJ6LuYK1re+7YvQ8dTi" +
            "fW5y6H0Wh4YLaU/SM1j+JyUX0JNCo1pJhpjApMYPakRAeROE823TwgCQJa2xx8p4xJH8nhqqpyHX4jAGIRM2CAS1EqWlrtU0QphemW6qCQkGA+" +
            "E9pmsdGRgZkQSG+6B1rsbdj13n7cbe/AoOQkTJvyhN/13TwkSiJrabVzZsAAr6pW1NU3UOQK3d3E3SkI6Gvpg4OHirFo3vM8uiVJDBhIz4rLVz" +
            "jk5JnP0KkoWPHqQvTuFXKPu0mWGMQiZqAWhPQ2l/7j+nVnm8MhUj3Xs70/aBhmTJ2IS198xTMaRTcp4rVB9deHa1U3sGHLDh5cv1n1SgCuLw2f" +
            "PcDPCsQgFjE5Y/z48fL23M31zXb74eraWpiMJpV1DdS9Qal35dJF2P1BHg789QjP7RRoZAw9f26diqyXXkR7h5MnnoOHj/OsqLveH2Ya100MYh" +
            "GT2GLMkiV8wj7Vu7P0Qrng9riF7gN1Vycl9sOaN15FXX0Tz/979ubjUNFJlJw9z+VGj3wEr72yAJlPT+A7Z+u77+MvhUe5F/Q4IN3EIBaN0dn8" +
            "GEbPBSuX5pVcLGWKqvia21uY3dka6C0d9sD3qts32Imzn7KC4mNs7ktZbM+BvHtkSi9fZDPmLGC3G2sY6er0dfpINzG6M2X6yE9NJUsEwYhfHT" +
            "p67McxkZEx/fv21ZyKEjiQ6J6gHhkRxju1YUNS8NrqDbwahvYO4TO99GUldr13gNcFU5CJYkO7deeOeOjosQZikLouJr7XkUw/lNChg+p+0fEz" +
            "KD1fgfDwUNTVNWLY0BTcqa3HyqzF/Eh2u66W7TtYcN8jmfCwh1I9E76/rwC1dQ0Ykz4CTqeC9NHDqXL6blTfkQ981IND6cMcy/Ws+NDH8oe5mI" +
            "iiyKje6xeTsgsV+ObW97iY/F9czdDVApfT3FyemXp8OV23rseX0x61/+X1/F/eePGsI+j+dwAAAABJRU5ErkJggg==",
        // 48px
            "iVBORw0KGgoAAAANSUhEUgAAADAAAAAwCAYAAABXAvmHAAAOEUlEQVR4nN2aCXhU1RXH//e9NzNZSQaSANkIS1ATCFCIQaCiFWxBsbhMooKSFk" +
            "G0UkHcSj+dBJe2sjQUsbKIUmr5yNCK2IICFa1B2YVsQFgTspEEssxMmOUt/c6dvCFNMoAKtl/v9+WbyXv33fs7555z7rnnDcM1aJqmMZvNJpSU" +
            "lLDS0lLNlp+vgjGtQydmycwUUlJSWGpqqmaxWFTWsc+3aNJ3eJZZLBYC0hhjKgDl0h2GaU8/HdmEJv5vJCKxlrEmW/s+AKxWq1BaWkrC0/PfSh" +
            "j2bR6y5FtEW6bNDzPdOre71+4ZYzIGZRgkIT3IFGQODQ0doKnEBTBBgNPpPOFyuxq9srrP7XHtMYQbC97J/f2FQGNeFwFIY/SZm5ur5ufni5/s" +
            "L/hRsCn4qciIyNEJ8XE9+ib1Qa/oGASZTIgIDyfT8k3CGJrtdrjcbtTW1+H0mXKcraw639TctOui++KbPx4x5tPMzEyl/fjXXABLfr5oy8zkGn" +
            "rsuacf6hYR8aukxMTBw4ekISk+Ad3Cw1WDQVJVRWWqpsHr9Qr64CSGwWBQBcYgiILm9cpCi90unKk8iwOHC3GmoqKopbn5N6sXLl3fca5rIoDV" +
            "apVyc3PlX7z4zEAYjXmDb7ppwpiMDCTGxakGSdLcHo+gKArjGmfMNyjrMLSm+Yxc0/iKiKKomYxG1SvLrKKqSijYswdFR45shcczZ/lvl5Tpc3" +
            "5XAZjVamW0pI89PyczJjrqrQnjxvcYlpqqMMaYy+0WtDYg+vsmjZ7T2p4NMplUTdO0r0tKxK07tp+vq294cvUbeflkUrm5udrlHDzwrBrd4xNo" +
            "j89/1jqgX7+ceydMRFxsL8XpbBVpckHgJvudm6pS1GUIDQ1RqqprxQ+2bsGJU6dyVry+KJdCNMdkXQsRkMCaYxXpicfnz1uZNmhQzrTMLCUmOk" +
            "qzO5wiTXat4KnRWDQmjU1z0Fw0J82ttbHgm+wDuv1Vt7bkDBs2ZEbWpHs8kkEyut1uiNcQvGOjsd1uNzMaDSLNCWDGzOefqV618Pc5gXyikwlR" +
            "eKSQ9rM5sx8YNDjFlp2V5ZUkSSJnoyjyXZtu+3xy1rXvUBSj4CDLsvzehg2G4qJSy7t5yzbqbAEF0OPwBdnZNywict9jU6dExkRFc61cC5PRnf" +
            "Zq/cJkMml1DfVY/ef3mxzNTendpdDTHfeJTlR006tpf5w4frw5rndv9VrB645aV38ey1euw4o169HaetEvWFd9XS4XIwZiIaauNjg/GS0PdXh0" +
            "3uzMoWlp438waJBM0UaHV1WF/31beBrnXF0DXlu4HINTb+TXtmz7zHe/TQDdvHSnFkURxEAsxERsehbQSQDKDslRIsLCFoy5OYMiqEDDKooCry" +
            "JDEET+R991QWgyAlFUtZMWO8K7PR4sXLoSWfffhVtHp2PC+LFoarb7+9EYuk989sVuLP7Daqxb/wEXTlM1gZiIjRiJ9T8EoESK4v2Jxvqxyf37" +
            "D6Qd1uVxC0KbFgyihP2FB3C68jj/ToLo9kxwFD3oe1emoMNbX8vD2NEZGJUxnPc7eboCYaHBvA81GqPhfCNeX/QWvtr7NSZNvAMVldX4+nAJ3F" +
            "6PEN+7t0psxEisxHwpjNp8Of2s+c/NGz4kjUmipLpcLkiShHdt76LVZcex6t2Q0YqUXndgYP8BuHPMBGiaigOHSlBffx7DhqSiV89ov2A6fG1d" +
            "A5YsewcZI4ZwKFlW4PF6uPk8bLmH9yHtb/vnF/j0868wZtQI3P2TH3GsG5L7oamphY8pCpI2fEiaUHLk6DxN0yj5430kAmeMKZPnZEemxiePpM" +
            "TM6/UIbZkLahrOoKyBbFXgIWt/xUaU1fXEyLQxWL5qHUKCghAfH4vFy1bjrh/fjtt+OJIDkUbLK6qw6A+r8JDlHozK+AGHlyQRkhSMpMQ4FB8p" +
            "gygK2Pjhx4juYcYzs6cjJroHN1vqe/BQMeY+NZ2n44riFYitR/fIkZPnZEd8aLM1EbuUabORGSlhCLu1T2JiJGWVbo9bIO23XmxFXKIZpxoNkB" +
            "UvHarAmABZ8eDNFeuQmBCLqQ9OhizLGH/7aLz8Wh6lGujfNxEN5y8gb/kaZE95AMOHDfJpSxJRXXMOe/YfwunySjgcTjQ1tyDrvrswOPUG3scr" +
            "y7QHwPbBViT1SUB0VHefnzHGiI0YyytrbgWwmdgl844dXIAgk2FUvz59mMEgKRddFwVJlFDf0IjCsr0+Z2EiaFXIzB3NKkrrT+DFZ2fh7dVr8N" +
            "57a7Dy7RV45MF7senv2/Dc0zOx3vYRbh97C4cnHyj4cj+27yzgq9IrJgqjbxmBW0ffzDWu+wsXUhSxa/cBHCoqxUvPP+U3SfqkdL1fnz7S3gMH" +
            "R5EAxC41NjbyJ4OMpjQ6jCiyykTBF6US4ntj0dz3kffnBTh8+lN+jZaze7QJDrsJZytrAE2AKSgMdrsTo2+5GTt2FuDEqXLU1NZh9qxpqKyuxb" +
            "K316LibDW36ZdfnI2bbhjgd3Stw65Mh54//eVvSIiPRUhIsP8ej1SyyviByWhKo/+JXaIz7VirVTKKaozJZCJN+LdKLj0YokKTkBI7FhccNaht" +
            "KUNCjxSkZ9yNHTt3YdaMbDw6NYt2Tf5M8oC+WL12AyyTJ6L2XD3mWxciIiIcC349F8kDki6FX4r3rHMqYTAYsHzJAixbsZYrIrl/kl9IYqN5jE" +
            "ZjDDGnACrl22pY3fHw0NCQgXQMVBSZRm0LbSJPNh65dxqen74AieZhyLjxJ7CMm4nk5CR4PJ62Ld/oz0lSbhzAzaSo5CheePl36Nc3Eb9b8AKH" +
            "1/cNvkm1hV690T1yXrrubG3lKxrVw3wpNDPG2YiRWImZ2HkYlYwGMm46VKBjoxWggSlkPvnok36bPHLsBHdoPQzSJ927cWB/Hok+K9iDkelDkT" +
            "3VguAgkz8yBcqFWNueQ87/6hvLMWnCHTBHRvjDsU7GGTVN5cxXW1ahgQGR78AcRBRRWVWL2N4xnSCoPf7zh5A99X6YjEb/pIHScK1NaRcam3nY" +
            "3L5zFyZPuhO3jcnww1+ucQFkj5fHxytlinwHBoNAoVSWEde7lw+8CyiC183lajLQ9bbN2H+wCK+8NJc7sL5iHRsfizGBMxMTpdCOmGS709laRq" +
            "UPUZR8sTJA01Eczlb07Bl1adAOk7RPyrpq3OZVXw5FfX4x8xG+hwQH+9KLTmcPWkVR0oiRWImZ2Hll7PPcXNnj8dTRiUsQeA4XsOk3KcQ1NPjq" +
            "Ul36zhW0rjuyIAioqj6Hl15Zwh3dbI4IuGrERozESszELpnNZr6RuTzuwtr6ugnJ/fpqmuvKBw8qXh07fgpD01Kuqiaoh069rELngn0HC7kvUb" +
            "iljY0y1EBZLfcjSdCoMEasdI3YhcZx4/hG5nJ7vzxVXs6LTpeD15d2UMpAHDl20qfNAKvQlcYpAJDWKcZv3LQV424bjZdemO2HD6R9ukZsxEis" +
            "dI3YpXyqEpNNw/Gv8oqKpha73RwWEqLJqtqlGHqm2TMmCt26hSH/b1uQed9EXwzn0aqz5ugZCo+7dh9EQlwvFBYf5QL8cla2f3O7XMQh1UiiqF" +
            "E1r7yiopFY6Tqxk7ap1C1uynuv+fyFpt1U7jMYjKpemA2kTQKbkvlTfF6wG2crqzm8b7/ovBJ0LSQ4GKVHj2Ph0lXo3SsGr748j+dJ9Ix+mAnU" +
            "iIWYiI0YiZWYid0nsoVDaQ5n6+IDhws1WZEpxb6sANRoFWZNn8Khjp88w4Wge3p0aS8MOf2v5j2BRx++jx9YPvhoG89M6Rl9g6NVCBQQiInYiJ" +
            "G/V7C03WunJZaTkyNegKf48WnTbugbn6BebDuVBWp6rC4qPYaVa9bjh6PS+Q4aHBzUqW/7PYEc+POCPTzBMxgkDOifhJHpw9DdHNH5OU1DsNGk" +
            "nq48K6xYu/ZYdxgH5eTkUHbNJfXT6TUXOjiPSh+x4ZH7H5Bdbrd0pWik2y6dnDZ+uJUf3BPjY3l+Tyc0RVFhNnfjJtT+0K630qMnUFxahuLSYz" +
            "xvmpL1U55S65qn/kEmk7zurxulL/ftz/rT4mX57etDnepClCDNmj9v2xRL5vj0oUMUh8Ppr0xcTb2nucWOw0VH+GdjUws8Hi+OnzzNTa1vn/hL" +
            "mWWH9OKiy813Y1rx7KkP+M8HYWGhyr5Dh8X3bfnb33598Z06o/5cp1yIOlyQnU9s2b59X2zPGCpsaVeqDemaor+IbuH8oNK+7d77NT8TLHz1Rb" +
            "8ZtQ+9docTYaEhSEqM50mivrLBwcFaVU2NsGX79kYDY0/ohbf27T8ukGSpqals2WuLTtZWn5u5aevHzOPxyAaDgVLVy66CXqHQU2bdISnKjLx5" +
            "GD9m/iV/sy97VXxmx9oE3/LJZzz1Pni4GFn33819y2g0ajQ3MRALMRFbx+JWJ4naXvVIVIs8erQsd8PmzQbZK3vpnKov69UIogPSJz03I/tBHC" +
            "os5WcFOhvrTiwIAibcOZYfiJ795QzuyEaDAYqseGluYiAWYupYFw2YTlMVmB7IycnJfeLXz8ZSldhy9yQlKMgkuNxu9k0q1LqWjUYDpjw4GXlv" +
            "vYvHpmXhHx/vRIvdwb9/8dU+bj6yosBoIM17VdvfPzIWFhetWvnGktzYkG4B39Z8by849Gi181+7sWXbTl7gykgfirq6Bu7oVFeKiAhXKqtqxE" +
            "0fb73qFxzf6yum9tHq+r9iuk4v+SgtaPMPjcA9Xi+rqKoWvty397q85Lsur1k9Hq9gdzi+v9es/xcvuv8vfmoQ6MceXWms0489li71/fO/8GMP" +
            "dGj/zZ/b/BtDt5CT4dsZoAAAAABJRU5ErkJggg==",
        // 64px
            "iVBORw0KGgoAAAANSUhEUgAAAEAAAABACAYAAACqaXHeAAATsUlEQVR4nOVbCXhT1bZe+5yTpEmaAsVCaaHQUqZSZJJJEC4IoiKgaAIIDnhR9K" +
            "rvik+ZHNoiUgaZrheFKyB4RTERBwSR4aIFhQJShs50gkJD55amTZom55z7rZ3sGGqHlAfo+1jflzZn3P+/9tprr7X2DoFbK0SWZTAYDJxerweT" +
            "+6QeAEwmExiNRokQgqfkWwYIbqbIQPQmIxeVmortSHFxcZIvj8XExHAAwKX17i2b9AYJyM1TCLkZ79QbjRz2qsFgEL0vbNy1SyNaLKp8c3Ykzy" +
            "t1kqOOEuMUSiKKdZawkMhsXqezz5k0yer9nNFo5NFaTAYDKlD+syqAGI1Gzpv0pm++0eVlpQ+yWqtHOkRpmCyLvQDAXxAUbZRKJciyyyAI4aCu" +
            "rg6cTkcFAFQTwqcreO6YRuN/OLxbr5OzH37Y4q0Mww1UBLkRL3GDosSNRqMy+XLOA5bqmskOh3OcWu3XsVWrAGil00FQYFvQ+WshsHUbWaNWy5" +
            "Ls4sARAlabjZRXVhBLdQ2UlJfBVYsFrl6tAput9rJCIRzQ+Wu/7dOx616DwVBXv80/TAExMTFcbGysTAiRkfipvPMza2ttcwWFIjo0OBjCQkMh" +
            "LCRE6hQaKmnUaqJQKtHFEUmSiOzVOPvOcRyqRHbU1clWm02+VFDA5ZvNXH5BARQUFoLT4Ujx81OvGRje/VNUhCzLJDY2lvjqW26oAoxePbBo+Z" +
            "Jnamptc1UqVXRE584wsE8fsWuXcFmjVXOiU+QcTidIkkQ/rlbJ7xqmtsAsguPoRyEIwAu8ZK2xSTkX8sip5GQ+9+JFsNvtKVo/9Zql89/cUh/L" +
            "LVGAHp2SwSDGrF4+oLrWuoLj+HsjwsJg6IABYmREBOE5jrPb7SAiYTdZ9/Tms+B0yZTCcxyoVCp8n5SdmysnJiXxufn5IEnif/z9NPPiXp2fxD" +
            "C1lAtpqcmnpaURk8kkLnpvyewaa+3qkOD2upFDhjr7REXRqQuJI3jswRspaD2oRFQEHianpUmHjycK5sIii1bj9+rS197cpNfr+aioKLklQ4K0" +
            "hDx78fz4uA1OWZrTK7IbTLzvPjFAp+NrbDaPQ7uZwhynVq2GKotF/G7/fj49OwsEwm1cvjDm+fpYmxPiy03shfEfxLcpq6z9nBBu/Nh77hGHDx" +
            "7MOUWROJ3OG97jvliEIAgg8Lz8y4kT0sEjR3hZlva1be03feHfFlb4qgTiY1QGqjvuaFNSWbS3des2g8aPHOXsG91bsLp7vaXj+0YJDjUUjVoN" +
            "Z1NSnfsOJwiVlRUng1q3f8BeWooxBTSnBK6ZNkjv3r3pNFNSUbwDyU+dOMnRr0+0UG21UuJ/FHkKzt0+YkFMiA0xIlbEjNib62SuqYsxMTF0en" +
            "l9acwGQSmMHT9qlLNLWCeFpbqaeuabKXQWcH+aE8SCmBAbYkSsiBmxI4emniWNXWBz64Jl78xySOKW+0aNdI4cOkyosVpv+nhH0t6WVf+4Kb+g" +
            "1WjgcOIx5/6Ew4KC459ZtuCtj5uKE7jGxj0+8Oaq+L42e+37Ud27icMHDeZxzN9s8my6s9XaIf+SGUNkeuyLJSA2vB+xImbEjhzcltAgcK6hkz" +
            "jXy7LMWSxV/wzp0EH70NhxgN4ebrIgeSRxLiUD5s5/B1au+whefyMeikvK6PXGlIDnMejCD35HrIgZsSMH5IKcfFKAESMqkwlNf6ZKrR4xcvAQ" +
            "J87zONXdTIcnusmnpJ2H+FUfwsQH74UVSxZAm9atYPcPh2jbLAZoyGLQD+AH3+FwOAAxI3bkgFyQE3JrWgGyTFJTU+V1369T1disiyI6hcl39o" +
            "7i6pu+KIkgis4bRh5JIPjKyip4d+V6ePLxKTBh/GhQ+6ngkYnjoaS0nN7nrX7saWYxNTVW+OFAAqz74GPIyrkAPM8D+irEjhyQC3JCbsixUQUY" +
            "TSYaPBScq5im0Wp7DBkwQGL3SLIEDqcDRFEEnuOB5wUKwOl0YEz+O2DYo/i/ubHLev5qlQXeWPwejBh2FzwwbhTtRXz2srnwd9El63V87tekZH" +
            "h10VJIPHmG5h1LVvwTyisqmd/gkANyQU7IDTk2rABZJnq9XlplXKW2WmsXRoSFyZHhEaTWbnc1RjA7U1DtLt8QD9t2rQcZMBpTAMfx13hrzssc" +
            "m3JgSB7vq6qywMKYldAlrCO8+NwTLqXwPH32XEo6RHbt4rmf5Rl2ex28v2EbrHp/E0yeMBZiF/0d/v7C0/Qdx46fps9aa2sBOSAX5ITckKO3FQ" +
            "jsi95k4ojBIC5auWSMn59fD0xpeZ7jRbsIAi/A3kMHIPFcAgzsPQhyy49CekkVOKwKKCi6DPeOGA3DB/zFk9knp2VSD45gevfq5lGCtw9h5NMy" +
            "smHt+i0QHdWdkmcpM+92hnh9xtTJ9DymxyhHjyeB6evvoVWADpbFzYPOYaGe9/n50WTJIzzPccglOy+vR9lF2xhCyB6aOQJQs/1NAVhzAwBLdY" +
            "0+vHNnOaJLuIxaRkoIPintOFy0HIH8xKM0bccy1pEMIxDeAV8n5MGIgaOhtLwSVqzeCPa6OgjrFAK79x6C1q0DYP7cOdC6VYBHCWzMH//1DKxd" +
            "/zFMffQhePihcR7zpiYOAPmXzRAS3A6OJiZBRJcwOJ+dB1s+MUFpeQVMmTQeHrwPlQ7gdIpIFAqLSiA9IxuenvGoR4nIAbmEBAfLeRcvIs09jO" +
            "tvCpBlYiBE3LhxY6sz+dnjw0JDiUbtx6MjoREfAXju8TmwZkc2mMvy6DHta16iQ8NirYDMrBzYsOkzCOsUCi88O4P2FmaI/9ryOcQuXQcrlyyg" +
            "yYv3VIfk//qkAcaOHk5JEM7lzZnDHTNqGGRlX4CTSeegqLgUklMzYdiQAbDotRcgIEDnGVq0zEQIfPHVHujVMxI6BLfztIMOW6vR8MgpKydnPH" +
            "I0GAxX6TAgRKYt6U0G+j+3qnigVqsNDgsJlbBshecoQUsNvG98Cyy2cnrM6jmyKFDniJ8vdu4Gf38tvPLSLPBTqWjjAf7+8Nr/PEvv3vbZ157Y" +
            "3VxYDMtWb/CQx4qRIPAuf2Cppia+6h+bYPaLC+HEqbO0rfbt7oBli+fBnGemU/LMEaKgX8Jhl3jiNMwwTL5muLktjiAn5IYcvTkL+CcqNYrebb" +
            "fZR7UNDISOISGSw+lEDwZYl0EPXVFZCRbHVfAWjpdAlniosyogvTiXmrIsyXA2JR02fLQVWgVoIP6dt+H52TNg+ZqNMO2xh8Bfq4FPd3wDA/r1" +
            "puTZ2Mb5//AvJ+DXpHM0CkRlDB7YF0bcfRf07dPLM/69ZwBmAWj6q/+xGR43TKJD7xp/QwhVMHJqFRDAlZWXjwKAQ4yz4OZCPY/T4RjaKiAANB" +
            "o1Fi4900/H0GBYO2875FxOhY1fxUOZxeyyAJCA8ATUrSRwlgAUFZfQ4XHo8FFIPPoTKJQCZMycCr169qQpK47P8C4d4fTZVHjv3UX0HfY6B2zb" +
            "vhMSfj5Oj9sFtaWKHHxXXxoEMaEzg5u4a9S6SJZXXIW5C5bQ76iw+jMOXZGRJMoJuRUVFQ315ixgZZUQIi3ftEl38UJmVFBgIE53nK32t+DHpQ" +
            "wOVNAWKqrKqFbVKi3Y62zU/ANbB8K0WdMpkZnTHwH9wxOgsCAfrFYLdA4Lo+8YNqQ/dWJ5Fy9Bn6geEBrSHsxXimDtB1vh0mUzNfHRI4fC6HuG" +
            "UhNn7TIzbiz7xGDpmSf08OvpZNj22Vcw75Xnrhke7D0qpYpDbhmyFIVc58+ebUHunlmgXVsLfyFP1vlrtcBx1wYeGPjgUAjuEASPjngZVEo/OJ" +
            "N6BlKKd9PrztJQCvyHAz9BZmYODOgXDSviF1/TUyPvHgRL3/uQvnve3Dk0uotftQFKy8ph0MA7YdbMxzw9Xr+3GxJGEKe9cWNGQER4GHy0dcc1" +
            "17wF20VusizrkCs7L8S6rETOzLZ18/NTa+5o00ZGp1H/Jej4VAolTBgzkR7XVNdBUfV5mDx2CnQPGUwtIaJLZygsLqWksTjKCzwNnvA4NCQY/P" +
            "01cLmgkM4AhxKOUfI4lT0x/REXcVH0BFG+iHc4vGvPQQjv3OkapXsrCzkhN+SIXAHgJHLn0kwmeqdU52gtCIJCrVY3GbsiSPxMvn8CLJu7EYbf" +
            "eT8EBQXSIVJgLgSN2o82qFAqKXkGCEFOmXQ/Pf7MuIs6rgfc5FnhA725LwkXy/7o0OB52LB5OySnZsDUKROarB0gN+SIXPE4zWT6bQjwguB0iK" +
            "74uynBBqnC6Lqeq3ZPZMzUJJqLh3dx9YJ3/M489rDB/Sm4ktIyiI7qAeGdO3rN5b5nmpQ4ITSE3vxvE6SlZ8GSt/+XBl1NKYApWhAUnkxOgOsU" +
            "7HEaELkbxKQFp8Dg9kGNgsZ7hw7qdw2glhBnyrpccIXGCr8knoI72gZCfNzr9D8bDi0RgX0RnU4BI7HrzvllGdq3DwKVUkkPG3oPC4Nlt4VcD3" +
            "mUzZ+YIDMrF0YOHwQvzJ7pud4ceRaIIVd2jovS611r9EpFpdPpdNhsthZpgAHLyrkIIR3aecZnY8KcXEsV7QEvSvDW/JfAMOVBqKiscrUnij69" +
            "D7khR+SKx1F6vczFutcle0Sqs2prbdbSigpCV2l9qMF5C83C3I/cyLoRUyiLCTBkrqi8SmeRkA7tfSrNu61DRm7IEbni+VgAVy6AUlymEwnB5f" +
            "kakCTfybPGO4UGQ+6FfE+YeqOEBUHMkf7083F4+bU46mzZDOJbxVgG5IYckSs7L+DaPlZMMTJ66a35aSXl5R0dTofEsSqHj6Lz94eS0go6t7cN" +
            "bOMBf73CorlTp1Og8moVdbIYQmNtEktmWDVC8UUBtE7odEgl5eU8R7g05IqcCSES6ypXZqRQJF6tqgKr1SZTjfsAlHl3nIIw0DmZlNxoAbM58S" +
            "6nMWJYkdr8iZGGvE89PgXWrYhpEXmZlcutNhm5IUdvzhz+SeudRtGq1KoEvOmy2czR7MtHEkgWwYwYehctTtIgpYkydmPiXU7DeCMn9yLs3Z9A" +
            "p1ZMkDDERh/gnSM0K7JMM0nkhNyQozdnAf+Y9EbcyQARAe1OncnPLsw3FwT3ieqFjvB3IXFDwoKesWOGw85v98LmbUZ4btY0VwHVHTg1jdHVk1" +
            "jtwR7HxCg9MxvMV4rhzuieMO3RhzwzS3M5QmMOMN9cwNXU1BT2C4s85c2Zo3e59vjwc+bMuSoIwr78ggLZaqsVMQmCFgwDjAGenTUdfjx8jGZ4" +
            "SB6V4CtQzPuPnUiCL7/ZC716RMIHaxbD8399nA4vJH490ydyQC7ICbkhR7o+QOg2JfCoktXIdP5ak7mwkOReyCMqldJnM8ZeQdPEcHfyhHHwxu" +
            "LVcKngiksJzZTHGamB/aPpGMd0GZWINQIslbF72JToKybaKSolIBfkhNy8uaJ4r0BSlaw2rfbLSyk5Hd2rV/cZUx6V6xx16C3BV2Hh6I4vv4Pd" +
            "P/xIK72oFHaNNtrI3M2eReDf7/sJvt//Ey12YnFk1Igh0Cm0gxfc5nMIvEepUErbv9pJUtLTz4dHB/V/Vf9qLX3CbQHE+wG2ijpvWexTQPit0y" +
            "dPFrt37cqztQGfPbl7Y9Ou7w/CFzv3QP++UTDtsYnQMSS40WcYGW/PjsPn9Lk0OHY8CTLO54JOp4We3bvC2L8Mp1Uq9mxD2PA81ibP5+SIn3/7" +
            "LQ+y+PSKBbHb6q8Uk3pPkZjYWBI4JFCRlXjlbHTPnt2f0OvlWru9RVbg3ZvoC3Z8uRvO51yAyIjOMGRQP4jqEUlLXw2BZu3UT2ww88M1AiylJ6" +
            "edh+6R4TBz6mQaDTakBLcCpH+bTCQlI+N8t6Ed+pYfL3fExcbizZ4xROqDYBqaH7/4SZmDbY+Mf8CJuy+uZ1+ANwlc4cVxnZ6ZQ8elQiHQajMK" +
            "HuNQCdD5u0C5yXhvkPBu+0phMRi/2gPnUjLh7QUv00Ko93Nsn8CZ5BTn1/v2CkSCp5YvfPuThvYJkIaA43Yzo9EovxK3KCEkJHTE0waDqFKpeF" +
            "+TDm9paKziuQJzEV1AQe++dftOqHM4ID72dU8E2FCP1s/4cGlMo1HT8jpbGWKFFbvdLm41GnmzueDntTFLRxkMBrq9rz4+riHQuNcOw0SdLuAl" +
            "85UrNbsPHqC7seA6hJHx9uB4jGO4a3gYjelx5QgV8vV3+68pd9dXIKsC48IpBkkZ53OgW9dw13WvNhErYkbsyAG5IKcG8cEftEWGEaPLZDwPR4" +
            "+fgvc3fELL5ZhWM9LsHvyOVvLaong6M6D1DOp/J8x64jHPvTdsiwyKe1uJgC/gQN548MgR4WxqqhMrq74GN00J61EWJ9w9ZCBdGsf6HiOD63pY" +
            "ZGUKVyoUNMJE3/HG6y/CM0/qPe9CTIgNMSJWxIzYkUNT+4i5pkDGxcXRXRUrF8U976xzHtyXkCBcyL/kwMyvqaJHSwX9AFoEpre4IHrgx5+pYr" +
            "DiGPPuWtj57Q8eheGYRwtgi60oiAUxITbEiFgRM2JHDv8vNkpK7hnj5KlzsGb9FmraOCus/9enNAHC5XOsJ+IwwWwQlcWe+b9slCR/pq2yjBCu" +
            "EX64aTtVwH333gP3jx0JSWdTQavV0GGBkSXzHQpBuLlbZW/1Zmk2S2AAFRTUlkZzf/hm6Vu9Xd47svOMc/eqEf7WiOO4W79d/lb/YIKVz/GpP8" +
            "0PJrzltv7JDJPb+kdT3nLb/myunty+P5ysJ7ftT2d/L7fpj6ehqfb+bD+f/y/fsGEtiW/a0QAAAABJRU5ErkJggg==",
        // 128px
            "iVBORw0KGgoAAAANSUhEUgAAAIAAAACACAYAAADDPmHLAAAz+klEQVR4nO1dCXxU1dU/9703S5JJJgn7XiJLTARlFWVRcUXFpRpKP9y1aq1ald" +
            "K6UCajuLSI2PX7XOpStdLE1q3uBUVABBQUJLIZFSTs2WaSzPKW7/c/M3d8CdlJQkAOv2EyM2+57/zPPfecc889l+goHaWjdJSO0g+UBP0wSFiW" +
            "xQ+bN22aQnl59R9VWEiFBQWmhRMEswZ/HtF0pAmA8Pl8oig3V+Rs2IB3K2fDBsvv95utuZjP51PquZZ1JAmGOBIAJyKlqKjIKiwsNBoC0t2jh3" +
            "fX7t2W5jIHO1W3R9dDRKTFj9BJ09wUMUJBPaxs6dmjhwjt3l3RkODk5eWpOTk5uK95uAvE4SgAIi8vTwEAfr9ft/9QUFCgrisuHmIpZr9wJDRG" +
            "KMogVVX6G4bZU1GU3qZhWqqmZmgOjTAkUOLxLVb5elQnQzfKFFURpmmWqKqyyzDMbZZpbnU53auFqWwfnpW1edq0abUEzefzaXEBNA83YThsBA" +
            "C9ODc3V9iZz4DvKB6ih/WzDcuYKITIFkRDHU6nqigKmaZBuo6XTtFohAQJiuq6ZZqmVffBLagRRREOTRMWWeRwOEnTNNI0lRRFJdM0KRqJGBbR" +
            "JsuyNqpCXaq5tHeG96ktEGjThoMYdjqaxGHS2xMMBYM/Kd50orCsi02yzlOEGOJyu1XDMCgSCVOoJkS6YZiqophOl5PcLrdI83hEqscjdMOgnt" +
            "27i2S3m0zWAN+TIgRVh0K0a88eS1NVCgSDVmUwaIXCISsSjpBhmoqmqoo7yU1Op4tUVaVwKGSYlrVZIfGGJcTLo7OGrpTCwPZDUZHo7FqhswqA" +
            "KCgoUOw96477fdkOTZuOIVgRIkdzOgAA1dSEyDAM3el0igyvV/Tp1Ut069IFL8pITydvWhq5nBAEF4MO4NjCryMAJAQPCxAkCEMoHKZwJEIVlZ" +
            "VUVl5Oe/fvx8vasXOnVVZRYUUiEUtVVS0pyU0ut5v0SBTXL4IvEdX1hY/c498oLw2hnTZtWqcUhE4nAHFmGdLYGjTqhMkmmTdblnm2O8ntCoXC" +
            "VFVVZSlCGKlpaUr/3r3FwAEDRN9evQigpyQnk6LGVDZeABTvsTEfuDeOgYi5f/yOYQQCg3ceUgyDqqqrWRi+27mTvv72W2tbSYkVqKw0TctSU1" +
            "JShNvtghYKC6G8o5Dy562ffrZYGqf2Z+ss1GkEAGAXFBSYQgjL5/M5Q271MhL0S1VVhwPQYCCA8duAKs8eNEjJzc6mPr16UZrHwyBBvWOst4PN" +
            "YAqM/K0ji/+zal0PgsC2gaqycFUGg7Rj507asHEjbdy61cTQ4dA01ZOaygJjGMY6sugP7pDxvN/vj1iWBTtGachj+cEJABhSWFiYUPezHrz3Gk" +
            "XQ7U6X6zhdj1IgELQURTF79+ihjB05UgzOyqLMjAw+NxqNMggc5AHQ8d7bAW0meU8In8Ph4O9Ly8poS3ExrVqzxirZvds0TVNJTfUITXNQJBz+" +
            "wrRowby75jwltUFeXh4LPP1QBcCuEmfd7z9dUcVdTpfrdD0apWAwaAhFAeDK+LFjaWD//uRyuRh0vEDojZ2BTDNm8EMQ8AqHw/T1tm20fNUqCI" +
            "Rpmabl8XhUzcGCsMg0rAfn3eNb1BmGhUMjABYJX74Pfrx5o29m97SktNmqqt2iqgpVlFeAGSJn6FBl4kknUf8+fUhVFDbIwOiO7Omt1QwQTBie" +
            "hmnSth07aOmKFVS0aRMbgd50r2oYsE30P1XWVM79P//8PfAY/Pl+xKo7XBuIQzHWy/Hv1w/dO12QmO9yu3oHApVmJByxhg4erE4cN44GDRzIQK" +
            "M3sY/eSUFviOBxoMXQWhCKrV9/TUs//pg2bdliOF1OkZqapoRD4RKLrJm/v3POwrq86SjqUK4iYobo3axZs1LVLmmPOFzO6+C7BwJBvWtmpjZ5" +
            "4kQaOXw493i4YdzAwwz4uiQNSLih0Ahr1q2jxUuX0r7SUj011aMhphANR5409lfeMW/evIDkEXUQdRh35YPdNvfukW5H0pMut2tERUWlYRqGct" +
            "KYMeK08ePZZ6+uqUmo0SOJzPjwlZyUxLGF95cvpxWrV1uKqppeb5oaDoXXhqI11z06+4E1HSkE7S8AliUwBQvVdsdc3zUul+NRVVFTy8rL9cz0" +
            "dO3ic8+lY4cM4TEebtyRBnx9ggA3EjbCl5s308tvvkml5eV6Rnq6ZphGIByO3vbIbP9TPBwUFEBqrMNWANi4iYdwZ96fv8Dlct5m6DoFAgEjJz" +
            "tbBfgZXi/3+s5s3LWXsQhtUFZRwUJQtHGjkZqaqqqaRuFw5NH59+TfXpeH7UHtxnHZ8FN8p2hjXZP/muJJ+VlFRYWh67pyxqRJYvKECWwowaU7" +
            "0nt9Y9oAbiMM3MXLltF/P/zQ0jTN9Hq9alWw6olV4cU3LfEv0dtTCNpFAGSD73zwzgxTJL/udrvHV1RW6Ekut3bhOefQiGHDOKTKDfiB9PqmjE" +
            "SEsNeuX0+vvv021YRDujfNq4VCoeWKVT31obseKmsvIRDtDP47brd7TGlpqe5JTtaunD6dAzqBqiq29I/S9wQPITUlhQNIzy5cSMHqaj0zMxNC" +
            "sFqxqs9uLyFoUwFAA/FeSZSuudW3k5LcY0r379f79O6tXTp1KvXu0YPHe4RPj9KBhLA27IKS3bvppddfpx0lJXpmly5aTU1otR4yzkkjKsdxbS" +
            "kESlvG9PGe7/dbqlO8kZQcA39Av37atTNmUK8ePagmFDoKfiOEjgEegVfgGXgHHoKX4Cl4a+d1W5BMijtYEvn5+Sp81+ADvsdTkpPHle0v1fv0" +
            "6sVq3+10UigU+sEaey0h8Ai8As/Au789/7xWsmuXnpGZOe5XD/gem3+3//o4bogYHrSL2CaI+Hw+Bv+O+2YvSE1N/RkMvpTkZO3SCy4gZN9Efs" +
            "CWfmsIvALPwDvwELwET8Fb8Bi8Bs+pDeigVYmczbrj3tlXJaWkPB2qqY46NAd6vsBEDlTaUfBb7yYmud08ofTswoVWVI/q7qRkR01V1dWPzJn7" +
            "TFvMJCoHa/ShAbffO3uYw+X+S1TXzUhU1y6cMkXA2keO3VHwW0/gHXgIXoKn4C14DF6D5+C9NLxbfY/WnghDBEmPM+fNS9E07QVNU5MDlZUWgj" +
            "zw84+6em1DcJfBS/AUvAWPwWvwHLwHBgdjFLZaAKYVFnJ83wpX/ik5JXlYeVm5npudrSLChyDPke7nW/Fwrv3VXgRegqfgLXgMXoPn4D0wABat" +
            "vXarTsTYUzhtmjHz/tnTUlI8V1dUVOiZGbGJnbrp1kcaWbZ0sLqv9ibwFjwGr8Fz8B4YAAtg0pprtrjVUDf5+fki7A57TStpo1CVrjU11XTVT6" +
            "Yr2YMHc6DnSB33rTjwoG++/Y5zFiDvyGQaMmjgAce0h1GIQNHGLVvomX8uNJOSkskyzH2KqMl2hVwV+fn5VktzDLVWqX6/35g597f3pXiSuu/b" +
            "t8+YOG6ciildqKkjFXzTNPnZSssq6LmFL9PqTz7n8K2kMydPoGsuz2tXIWCjsKaGp89PGj1GWfrxx0bXrl27VwX1+x7y+28uys2FFmiRV9AitP" +
            "Kk6n/QN8nlcv8iGAgYXTMzVSRzYD5fHKHgW/EEldKycvr9gsfo41VrGXz0+u7dujDY7y1eRv/813/47/a0B8Bj8Bo8B++BAbAAJsAGGLXkei1D" +
            "rLCQ89aEad2nqArn650+cSJn8iCZ40ic17PivbmsvILm/eEJ+nb7DsJqoF9cfznNuetWunf27XTcsUP42M/Xf8nx/LYQAmlr2Nc5gMBj8Bo8B+" +
            "+BAbAAJsAGGLWLALDhV1hoDDg+Z0ZySsokZO8igXPE8OFH7LhvxRm/v7ScfrfgMR73kdt3yw1X0ISTRvM8vjctlf5n2gUwzOi7Hbto4+avDkoA" +
            "6i5sAV/rXk8OBeA9MAAWwATYAKOWGITNQ82yBFa83vKHW1wk6O5oNMprq5G9CxfFOsKt/ceffpG+3bYjBv6NV9CI43MT4z/efzSgL00aPwYrly" +
            "gUihzU/STgeG3Z+g2t+ewL/r2uEOAv8B4Y4GfGRNDdwAhYAbM2MwILsHIHht8D+dOTkpOGlpeVGTlDh6pI3YYlfLilbDeHTCwkVRT67/vL6ctN" +
            "X/F3N173PzTyhOMYdBnnEHHgnM7Y6iB4BK01MEHrN2yidxcvpWCwmrUJaNL4sXTpRVOoW9fMhFDKBazAAGsoijZtMtIzMoZaVWK635//bEFurj" +
            "qtGQZhswQAS5iQqRo0zd/oum4JRXDvb6mly2OaFcuOVUTnHTKMOMAA/+nnX2KARh6fS2NHHV8LfJDkwZ69pbVWCTWHZI8G+MGqavrPW4vo1Tf+" +
            "m/i9Z49utHvPPvpw+SrauWsP+e66lY+1exl4BxZfbtksgA2Z5m98Pt8LeXl5zfIGmkQBViV8y2qncorL7coOBALW4KxjlP59+7IB0jIhQK9SE+" +
            "CjEENnBv9vfy9gQI8fdizdfMMV/Ltd20kgyisqaeXqtfxdc/lhDyZt2lJMv73vkQT4JwzPobtm/pwevv8uuvC8M2LDwVff0Cdr19caCuTCGWAB" +
            "TIANMAJWwKw5HkHTGiBuVZqWcYeiuND5zQljxzKTYiv0GjFm4qVX+J8QVFERpMVLl1Of3t1p9Akn8MpdhZfq40iLBaM5DKy1+reNyGLt9L3af+" +
            "q52HMD/Nt+cTWP/3X9e9mO6uoQhcIR6t+vN2UPHdRo2+xjPWobwHVctOQjrmSSluqh0089mab9+LzE8T+55Hwq2bmHVn36OS16/yM6cfQJB1wb" +
            "bQYmW776ylIUVTGt8B1EtKg5HkGjGgAzTbAqf3XfPcc4NO20YCBg9e7VS/lR//4xv78RAITyvQUbNaJkmAb98e/z6dVPHqEn3/otPfj3W6kiuC" +
            "/m1wi50DMmCI0xzm4ISYu5LVwugZW+ikKLPoiBj+96du9Kv7ypfvATzykEA4jfUz0eSnLHjq3vHnJxCJ4VdsU9986ndxYtZfDTvWk067brGXy7" +
            "+4fXxVPP4vPkail5PXl/YAFMgA0wAlbADNg1NVvYlAbAyaalaJc73e6kQDCojx0xQsOihsZcv0gkSkUbt1A0qlNmhpeOyRrA31dEvyGhRShqRW" +
            "jrd1/Q8k+X0LmTfsz+M56ne7dM6tunV0Jz1Gck1WV+U8c0RWb8vKqqanp38TL616tvM3OPyxlCP82bmgC0LviyF+/dV0offLiCvztxzPG1enjd" +
            "e0iwVqxcQy/881Ue91M9KexSnnPmKRxUwhCEYUaO9SAJfEOCLkPEY0eMEP96/XU9zetNihrG5cjQkxi2SgDy/X6DfD5n0LJmoByLJzVVwfp8uD" +
            "v1Rf2kKt+5ew89/Lf7SUlBDqOgtJQMunD8teTQXPxZUzXSjSi98vYbtG9XlN5f/w8+H8yYff086pHZl7UChg7JzOrqGvp2ewkt//gTNohgS/Tq" +
            "1Z1OPnEk9e/Xp0GgmjPel5aVc5AHfj5o+HHZdNsvrmkUfCno/yh8jdU/tESfXj3rHSLQfqx/WL5yDb23aBkVf7ONvz9mYH+64ZqfUr++vRPH2w" +
            "1M+eyIPIIwREiy3wdYABNgA4yAFVnWDJ/P90C+3x/1N8IDrVHjb9o049cOGul0u7IqKyrN0SecoGSmpzeZ5WMaJgl3FSlJQf4cNAP0/OIHSVFN" +
            "IsUi3YgtezOSv6X3171ISnKAP1cZAdqx+zvq2aVfTF1SrCd8sGwlvfn2+7R9x85a91lftIneXbSU/fCpU05nYWiuJpDM3re/jB7+4xPs5wPws8" +
            "+YRBecdyb/3dC1JDAw3iQ46KXz//QkzfnNLWwLICIos58/Xv0Zvf7mogTwWAzy4wvOpvPPmcxVyOpb9i4FD1oipiEtmnjymFq/ScJfEDBgg+op" +
            "n3z2mZnmTcuqochIQfSxDOG3SABQHZNBEtYlbs2hqELox2VnMzea6mVdumSQS3MTYFYVDQYkkSNkG93jfykmKcmV/Ajo0bATnn/1aRqdezJZZq" +
            "yg01vvLaG//+PffDh62aQJY+msyRNpy1df04Yvt9DqNeu45/7p/54l1A+afMpJTWoCCeyna7+gF196jXaU7OZrw9KHn28HuT6S1+7RvSsbbThu" +
            "4+Zi2v5dCbttA/r34bZ/V7KL3vnvh7Tog5iNADp1woms7nFMY/eR3y9ZupJ27dnHvT9rYP9a96+vTcdlZ9Pazz83kZYXEeFLIH8Sy2YLAI72+/" +
            "2Gz5fnrCKaiixVFGRCTR6oGljvDTGGjaHUFDpv4nR689PHKWpWkWDrvrECTRg3Y0W0KkI7qWTXHurVsxu9+e779NyLr/ARo0cMo+mXTqU+vXvw" +
            "Z7yfOnEcM/25ha9wAOXJZ//J9zltUsNCYJ/Ve+aFl1gDcITv51eyr89VwuLjdb0tjT8DroMx+7orf8Lf+R/8I5/jcGgM2FvvfkBLl6+imlBs/I" +
            "ZWgJbCeG+/Tn33kW2P2SVL+buJ48fw/RoUbhjbus51k4AVMBNEU32+vHv8fn8UZ1jNFYA5lqX4hTAjzpwszaENrKqqtrKGDlVg5Uaasv4xbpsW" +
            "XXzORZTaxaTCRY9RVI80O1HE0C3as2cfA2EH/9abriKHpiWMJMlAjJ+333wtPfqXp2jdFxvpiWf+SUMGZbGA1Oe2AVxM7Dz8h8cZfJfLSbf+/M" +
            "pEeLe+RSv2CmOyt+K6EIIvijbTv197h4cD/PbiS/+hffv2J4BH+86aPIEmnDw64U3I8xsi6Y6+v/Rj2rN3P6WkJNM5Z0xq1NvB1cAzYNSvd29l" +
            "w6ZNVkpK8sAI5WQR0UaJafOGgPx8thwjJKakuFzOysqAPrB/fw2VscKNqFf0YvT2lxY/TuuLV8WNQjxQyxeyvPH2+/wODwIAAfyYXUBsQ8jaX7" +
            "gHxmsYbb65C9hOePaFf9HMW6/j8KwUAsm8isoA/f7Rx3nYcDoddOuNNvDrqGJ7bICZLAQft3lLMa3fsJnWfP4FbdtekrAn8Bs0Esb1gT/qR6dN" +
            "HEcTTh7D7QM1xz6R16oMBGnR+8v5nrhO1y7fh4EbOxcYIYl0XVGR4XS5nFVRYwoEQGLaLAFA3Vt+YMucYOgG1rKLvr1jhk1TqhEW+pKVH1DQKK" +
            "EmyXCQGXWS4qohM942zUG0dl0RrfrkM2Zc3kVT2GiyM8/ORC7uyOnTLjas/vrE82wcInx6xmnjawkAzsOYDPDRq35+7YwDYvsgu1GmQrVGo+yB" +
            "rFz9GcfntxZ/e+CjmCb78iOOz6EpZ56SsOzt12sO+KDKygA98ueneCiBkJ51+sRmxTpYQA2DgBUwA3bAkIgWSEybFADAi/Km1z92vUPspRyo/H" +
            "SvV3Tr2rXR8T/GaGK/uDIYICWJSFMdsd4fnwM4gFQUhMA1LSIzpnqNqnSWfDAUkx852YNqBXswO/a7efMoVFNDo0aPoxt/diV17ZLBDz5u7Agq" +
            "2rSVI3nLVnzCWTp1Vf/7H37MjDrv7FNp1IjjalnrdrcNhOndxUs+4jCsHfRYHeJ4ZTBNo759etKUs05lTeJJSW4x8N/zL8bbPz/2HA8pGJ6uv3" +
            "p6rUmgRiluBwArYBasrgaeOcDy8Rse1+uzAw4QADlWpJf1HaQ4layqYNAaeswxCgINjcX+Y99b1LtXDxradzTtqv6cAjWlTT12TOIsQWY4iV1E" +
            "UxexAksIHVcGqKy8ko0fEKz839x5J5WW7WOG7NixnTIyM+jmG65KRM7QWxZ/8BHt2LmbkzcG9OuTAPm9xcs5bo+5+9NPObnWmG5n8IfLV9OGLz" +
            "fTyk8+Q7EG/k6qeBDuNXRwFr/GjxvF8QgIgryO5EdLA1Mw+uAyfvHlZv587lmn0sknjmq2aytsQaE+vXopn3/xhZXi8WQBSyL6sj474AABKCos" +
            "jHFBt36kJWtOwzBM1N7lef9GpDD2vaAuXdLpnpvyKVBdTtt3f0VLP3+LygP76MtvPmt4KZuwEjEDQSYZFbE0K9zT6YiN4wBwxapPae/e3bE5BB" +
            "ypmLSh6MtaberetQvHBb76ehtt2lzMAiCtfoRsQWecdjKlpaUmeqgcAqC9Xnvzv6xBEgzSVA7V4hicM3TwQAZl7KjhB0T7WpMdLHmKe/seeJQq" +
            "KmIxEXSk86dMbnFwS9oQKJtrGAYKTjgj1eEfQQAS2NroALGSPqMpzGHxGrkQgOY3xIpZo54kL+UMHEU3XDSbhvY/Pm6yxYREThDZCXEAfJfk9r" +
            "BKx/0QYUPwRI5tXTIzqUvX3qSqgoSKEmzJ5E3PTPQQaA6MmVDtOOejlWsYPPwNUDG24tqy94v484BhUPcPPPxXPg6fZY/mSZq0VJ6Vu3/OTLrj" +
            "5mtp3JgT+H4QirqJHK0laLfy8srE9aCpXvnPey2+prR3gBmwY74Icxh+qy8ecIAASGPBIisXjI1X4W72PLcsnxpTySat/GQtvf5hAfdagBzz+Q" +
            "+c9JGA9OndjWb/+mbKSPfyd6+/tZiNMPyWPeQYujRvGg0ZejwdMyiXThx3KgeFZM+TU7UnDM/l97379pOixKZrZe9HoIh7v01Vv/TKW3TvQ3+k" +
            "Xbv3ctsBLMZSpHuhJ1494xKOQUB4ZBFq2dPaak1AcnIS9evTi3r37M5DHkLfiB7C9mhpihnaB8yAXXxWlhlSnyF4wBCA2vzMGIv6I/kQixO9Xi" +
            "8XY27IAKyXuLMLCgSrSY9YJJwmGTAETYVSPWlUE67i+YBEo/kBLcrNGs0RtvPPOZV9aljdSLaQfv3Pr5tB1105LT6VHBM2O+GYgQP60injx9KH" +
            "H61mPx1DQqz3Z9LkeO/nJgpB/yh4jV5/i6u2xsDHcxLRBeeewVE+RDUBdEsMupaQFB4I14P+WTwpBsMb2qj4m+1s9A7KGtB8DYydTwyDMQN2nK" +
            "xrUX87tnZS6ln0Yd0+//YkoSjdcTKqczudzlgDWvBgMulj0slj6cwRl1NWlxNpULfxdGr2tZR/zVOURoPj7bWpzppMMiu7sccw5ezT2MjCb5is" +
            "ibfv+6nmOjNmtmfg17HZgxg0gAvXD9fJGtiPe7X07f9RGAMff7ORZ7DLyxM0mAlET5S2z8Gq+OYQBBApZdAG8Cqk7dMSYpuah0InY8cCoCjdgS" +
            "mwrbuO8EA3UAjrzgfuTDaJ+mHqEhdBBKul2T/yWIzJl/14BhHhFSNEySrKwkRpsbFfaoLI3p706ZpNdMnU89mWGJabzfH+D5Z+TMNyh37PKB5K" +
            "at+n7r0BHmIDm7d+zeM7mII4fOx8hV4sfJ1VLPfouI2BKeCrL89jNSx7fEP3aA+SeQD2tC8A2FLCNYAZsEO5GbfT2c8VdiULIWqaFABuiGLplk" +
            "UR2YCDSbhIJDfER33YBRwxjOsegJ/u6UKTR19Ew/qfFvejY+PqmFHDaeFLr/O0K6g5gMjfYC9069aFtn+3kwJGFX+H4A/aArX/xjvvx4I/cfAh" +
            "YLdjCjjJ3ercgrYg2eP/8/Zi5l2PHt1adR2cy70f9oOgiCWseiWplgDkxzWIbiYPcTo0b3V1jYUt1JpyAZtjFEqCeneoDpoy4WJa8dlymjBuFE" +
            "0cO4kyUrvV8slBiRAs8sZacD8J4EljR9K27f9JbA/zxNMLSdVUnvrlZxEx8PMuPpemTpnMEcfGZgHbk+Qzw+t4sfA1DjHD7jlp7IjEc7XkWuAd" +
            "sNtcXGwlJyd7I1GB1SurJcb1CoD0E4VhelW3qmF7reSkJNGWKlDaBpdMncovu2DYJ11wTwRy5OeWkLSazzj1ZHpv8VIOJrGrV7Ir4dvHSrYbNC" +
            "xnKF10/pkHZNt2JMnnC8eNP6wHAJ0/5XS2SVqjkfAcCAhhrwLsbSRCES++rxsLqPeqqqbp9mnP9iAAjvl/vDAkyIRQu1uF1CkQHqQlgiAFwONJ" +
            "oQvPOzMxXyAJvQzG1iUXnkO333zNIQXfHkBa+NJ/EuAjMWXiSaMPql0SO9YImtb0EGA7sd05AcDr5v4dcAyCQ0Kw795SkkKA0DCsaoz5JTt3c7" +
            "pX39496dihg/hv0KEA3+5WBoJVPKUMb0WCf9WMS5o1ddyC+4n2LBPXKmpqajMQDPI7AGzq+IaujfORhDFm5HAOCCHGIMns4B1I7FFDqdLh5WDp" +
            "Geb92wv8xqheAVAU5ZCt2JC98etvv6OiL7dQenparRm2lpI0CjGzJsFvr6BOUySFDffHDOPb7y2hTz/bwJFOPCdC1FgC1h7gN4RpvQJg6LrmcM" +
            "XWuh0qdwjRMIzbo04YlggLt5Yh9oDRoQDeSiwgqaH/fvARLf1oFe3atTdhlyDgdfXll/LEVVuCb89eAqb1HVPry5y8vNg8gKpUYDdOoSiq3MHj" +
            "0NH3C0IOhimHwsCre//Hn17IK3zkZ0xLX/7Ti+nE0cfXcl/bgsAv3odBUQSwBKZ2jCXVult+3D/UlOrNuh6t0DRNYMt1SGpHM9CTksIZNng/1O" +
            "C1FcUKO6SyTcOznaEw+/pySrqtwJfXA3bAkLFUqjfbMW48K9gUmiByco6Zph0SAJDujUyYc86cFGvTESAEt/78Ki4BW1kZpCeeWchZP8ghhFfS" +
            "1k8HfgE71pwWOYUl6rf36n6BWHHYFa62iLZjQgFboXINgA4YN+1DDXICYSiZZudbQdxSksILQxSrn9DrkT6O750OZ5sLNxecDocZO57II9rOmN" +
            "ZTNEKpOxGEEnALZi6osUxzDyQIF5Gp4B0JBRrOGUHxwguHO1k24cbkFqapOV4fn35us/vEBQ6YATvWAqa5B5gC27pl5OpLCGEpsQRtw8lYBlZR" +
            "UcHpxgdsud7GZO8JCM9iShdJGoczWfEoJJ4Ny8GRcoaiEyBUGcsZekzbBqLiqeHADNixAAjaZse2qYSQ2HwAiQ1ctjwSsbCz1YB+/agjyetN41" +
            "7SretHvIiS5/A7sR1g2dy3RBg9PimDdiPP/9G/PE1fbtqaAH/WL3/G4eq2jkRyBnRFBWOHXcyBpR3bxpNCc3O59YqlrI+nPyl79+9PPFhHGWNQ" +
            "YSDM0HEApZOXoBVxvthdOQCP3IdlK1ZzRjIMPtDgQT+iX7UT+Ikk0/37GTtuj6Wst2PbuAaQfqImvtF1PaKqqgMX62hXkIeceO29YLCqXZjVlo" +
            "SsJdgtiFoC9G3bd/BkFkK9chYSCSoTThpDl148hY3B9nge6QICM1VVkREUAZb1xQDqFYB7Y3njojzju63evT2L3UlJ2Tt27jSra2oUXp7VwtSw" +
            "1hAYM6B/X14UUrRxKy/3QoJHZxMAy1ZE8o4776e0NA8Xklqxag2noUuC34+ZvbPOmMTZRvZz27Q9thqCwMydlKQYkUhxRbddGHdEHNsm3MBYVT" +
            "Dl8RseRzHAIkh1eUWFtXffvliqdAcYgrH4g4rVLfwZq3w6E/B2knl7GelpnNuPWUfkGmCmEauN4fs/mD+Lrrrs0kSqWbsJsmUxRsAKmMVdwCJg" +
            "CUybvTpYGguWUJapmvrjcCRifVdSQlkDWpCd2gY0akQufbTyU87rg1p1u+LJqZ1IGAzD5LX7F5x3Bq9M7pKZQffMuolLvNmpIyagpDACK2CW6k" +
            "1jDBsyAEH1tyY/n1WFk6y3IuEw7AAVGxrCZ+0I5n+f1zeIx00kdcKQ4nh5BxqDVjyf0V6wyf5dLNqmckQP8/n4DTmFAL/uuR2RVcw5nIbBm08C" +
            "M2AHDO2YNksApB3gjBQV69Ho10lJSWJ7SYmJ+XlIWHtDIIcBFJjC8moQkiUQ3ZL5iR1BIt5j7eVb7d9B5SO1fP4fn+RaA/gu1ZN8wMxjR3QaLh" +
            "2rqpxDAayAGbADhg2N/w0KgJXYCq4wYhFh718KVFaaO3bu7BA7wE4op4IQKmrlIV/uq/gq3fYUAit+bQw9KBa5+tN1bNQhaQPW/opVa+mxp16k" +
            "u/0Pc2o5MnqwgmjOnbdwqbeOTiePN5qxAUbACpgBO2AILBviVoMZQdJnVC3xr6gevcOwLOWLjRspZ8iQDhmHpRaA4QTXCfX7kC+3+atvuGgEL+" +
            "hspzZY8edDLT+sFVy8ZEVikSq+l2Xb8Deql8BDOW3SuETmkvytI0kKLTACVlE9agK7hvz/JgUAVaWweDs/SmuCFC72pKQM2rh1q1laXq6kpabG" +
            "7AHqmAfDwsxNW76inTv3cK88+/SJiTIx7cFoEb/2xJNH0+pPP+eVxvYijVh6hmVjQwZn8Xq+Q5ViJsmKB8xKy8sJGHlSUpRIKLzVExVrgCGqvT" +
            "V0bqMmaX5sR1DMBL3gcrspGAiYW4qLWdVY7ZQtXB8QmBbOu+hc7vUfx9WvpPYYCkQcQCRsoNQMysXy+ob42I/1BqefOp7BR2q5XCXcUeN9XQIW" +
            "wATYACNgBcyAHTBs7NymfBJGWZj6c5FQqMbhcKir1q61kL/eUWlVshoHVgkhjRuE8i9SCOyx97YkEb8u0tHuvONGuvaKPAYabUE1UdQWhF3A6/" +
            "niS9MPVeYUeARMgA0wAlbALP5zoz21SXHFNiSoOTtz7pw3kpKTz62sqDCu/ulP1SHHHMNqsUMs3DpLuQEA6JQJJ9KN1/4P/91ey7ks272xUveV" +
            "N95L5O5jXv/M0yZwCTf72gUIA4aojuIN1gFu/uorevrFF400r1etqa5+c/7se8+T2DV2ftMcy4vthKUI9RHTNCzTssSyVatqLbToyIkWZM1KTb" +
            "Bk2Ur63yef53RvmfjZ1r1Q2O6NglK/ue0GTt2GwYcCk8+88C/67X0LuJgljEY5VEgNYo8FtBcBC2ACbIARsLJj1+jzNecG8WXjatBhrXO6XNlV" +
            "VUHr+suviFUN7yAtEG9HYqwtfPlNDr6AEC+49oppiSqf7WWMmTYtgzwFFJdGMUiUc5WEcu6Ywxg9cji3q+75bdku8MLlctE327bR48/93UxJ8Y" +
            "hIOLzRExXD8/PzjebsIdislshdqmc+kH9lclLSM3LLmMvy8posHNmeQmAfDhCRw+IP7N2HmUNQeyzxtupUA0dsoPjrbbR0xScco0BhKxBm+wYP" +
            "GsjzAV5vKo06IVa2xt6ug22TrAPwfGEhxbeMQRb3VfPvzn+2uTuLN68FliV8+fmiNLPU4Qpmfu5wOoYEA0HrmhkzlCFZWVTTwfsG1R2XsdZfTr" +
            "mixv8ZkyewfVBfyTZ5Xlu0waqzkhiRQdQ0WrJsFa39nHMwEgStgNK2iGHIGcGDEQTYGUkY+4uL6akXXjA9qR4RjUQ3hz2lx2eWZkb9+fnwkdtG" +
            "A4CkRP1qru+KZE/ys2WlZcbgY45Rr5o+PVHD51BOx7717hK2CZB5IwUB6wKxBhAlYuzU2IJX0UJA7GsW7OchjwFewvoNG9k2gJ0CwsQRlqqdef" +
            "pEbqP9OVr67PD9n1m4EDuFGBmZGWp1sPrKh2f7/97c3s/P25Kb8saERDTghGMXu5OSJkEIpl14oTp25MhDtm2sfVyGOkZx5WUffZJQxSAsAc/N" +
            "GUyjRwynlOQkXobVGFmtDDA1JAyoT4TwMXYHQSVVELQTdgP7ad4FPHy15J545pTkZFq1Zg0VvPoqgx+qqfnw28++nIzfm7L8Wy8A9q1jNeeSUC" +
            "hkeFJS1JuuvpoQe+asIep4qquOYZRt/eobevPdD3h9od1jwUwdVPH+0rJYNDH+PTPfsij32CEcczhYt1JqGbswIFEDwwPC2vAgpNF4088u4zTx" +
            "RDsae9Z44QxUA//r009TsKrKcLvdaliPnDL/Lv+Hje0NUB+1GK+EEMz97Z9TPKm/kJtHXzRlyiHfPLquIAAE1NsF2B8uW8XBEhSSXL7yU67JVx" +
            "8BAAACNd1Woea67YIgYHaz4N9v8mdUG/35zy5rVuxA9v5X3nqL4ptHq1XBwF/mz77v5paCDzoit4+vz0CzE/YjCMRtBfuyrZdff5dz+AAC6gW1" +
            "hSawkwwSydI3mEmEO4vZzj/MmxOr6NGI0LXH9vEtfjLcIDc3Vzx010NlhhW9xel0KqhI+fKbb3IqsqyzcyhJzsPXTeCQn2GFy1q/Q+MvqH7sEI" +
            "Yl5DgG7iXy+EEH+zz2AJWsOYz2TD33dHYReTFHE31RGn3gMXgNnoP3wABYAJOWgg9qlWjDwoS6mX/P3IKqquDTXq9XKy0r17lhnShdq24Ch/xs" +
            "z+6x4q/YZgspdNHUs3hiBfWJnlv4cr21CFvbDnlvOamEPRFQGzg1JZl3AG+KwFvwGLwGz8F7YJDXAqv/gGtSK6kgL8/kreRdabdUV1WvT89I1z" +
            "Zs3GgsXraMx6iODBUfDCBC7gsQL2+LWoJjRh3Px2Hm8bN1RQctBPv2l3Jam6xbDLsEu4S+UPAql6SFSyiLQdWn/sFL8BS8BY/Ba/AcvAcGwKK1" +
            "bWt1iRioG5/PZ/lnzaq6/d7ZMxRV+zg1Lc393w8/tLp37SpGDBtGgaqqA3bh6Mwk4j10+qXnc0AH4d5n//Fvyj128PcrbZup4ezJI3PmPsqu4J" +
            "DBA3l5+Oo16xMlaZFG3thGVwA/NSWF1q5fT+Btalqa0HWjWtf1GQvunlWFjSFbo/olHRQ6fr/fRNBhwZy566Ph0C8cmqY4HZr+6ltvWUhMTHbH" +
            "ii4eLiRs+QfYrROEXcCwlq8x4Bua7JFZurgegERACPsBAHzYHdg27uYbr+DZPHn/utcFD8FL8BS8BY/Ba/AcvAcGB/PMB909MfZgZ/FH5sx9pq" +
            "a66tFUr9dREwkbzy5cSFym1BXbf+9wISWefyC3bAct/Wg1ff3N9gZzD6R9Yf9Nggl74pc3XcVZRCAIw29uv4F+e+ctNOMnF8aSa+rp/bLcK3gI" +
            "XoKnzNvqqkfBa/C8teN+rbZTG1Bsizmf9shv594eCASe8KZ5tarqav2l116j6lCI8+kOJyEQcTAx7TxwQD/O/ceYzdZ7HQFAGBxxf1l91K4Nvs" +
            "9uTqdf33YD1y9G2BoLQ6U30BD44Bl4Bx6Cl+ApeAseg9fgeVs8a1sN0KgrwBsVP3y3/4bqquqPM7pkajt27tQhvaFIhCOFh4sQCFtvPu+c0/hv" +
            "bB/z3qKliari8vfvSnbzLmTY7UMajPbz5XtSspvXO+IjFrlwnKKewA/3fLebeQbegYfgJXgK3oLH4HXD26+0jNrMQpOGSL7PJ4yIdV5NdWh1Zp" +
            "cu2rfbt+t/e+EF2rl7N9evl8ZPZyclbvmjgBM2opQFnDHryB6DLaaAXUCxt9Af//cZeub5l/hvKQRym3isHUAAyunQOPZfr8FnGMwj8Ao8A+/A" +
            "Q/ASPAVvcdzBGH0HPCe1IUmDZIHfX6pS9dmhUEwIIMV/e/552rZjB29s2JldxLoEsDEUYBZvf2k5zXv0cd7FQ2b9YPYxGq9mjp6NCZ8//O8zvF" +
            "BEuoD4jJ1NQZj8gSdQV/Wzte/xMI/AK/AMvAMPwUvwFMcdrNFXl9olagM1hYbe+eCdGaZIxsKS8RWVFXqSy61deM45BBcR8wbcgE4UOKqPJFCo" +
            "V/TwH59kdw5CgR29EMNHr0fPhoBgYuf9pSvY30dSCpJJH5j3Vw6Pg2D559/9y3qLScDPh6v36ttvU004xGN+KBRarljVUxHpkzylNqZ2475s8C" +
            "m+U7Sxrsl/TfGk/KyiosLQdV05Y9IkMXnCBFajMKIO9dxBc4UAaxKgyrESqK43AIFAzT8cgxXCUPtXX3YpxxEwJGAByWmnjGMVD5IGI8K7sAUQ" +
            "5IGfr2ma6fV61apg1ROrwotvWuJforcX+NwOakeyN3zm/fkLXC7nbYauUyAQMHKys9WLzz2XNzfigoaHYEFFS0huLYd6Bff97k/8He9KkuTmEq" +
            "/Y1RwuXXM3icQLEzsytl+0caORmpqqqpoGgXl0/j35t+PY9gQf1BF5yyJv2jQFSQp3zPVd43I5HlUVNbWsvFzPTE/XIATHDhnCU7WYkevM2sCK" +
            "awJU+cIwgCgeqpjZBbehkLE8N1b7QOPQ75ebN8di++XlekZ6umaYRiAcjt72yGz/U5zSXVCA2HC7zqx1WJeL+676bXPvHul2JD3pcrtGVFRUGq" +
            "ZhKCeNGSNOGz+evGlprA0am8o91GQ14Lc3psHsmULo9RWVlfT+8uW0YvVqS1FV0+tNU8Oh8NpQtOa6R2c/sEbyqiOep0N1rnywWbNmpapd0h5x" +
            "uJzXRSJhzM3rXTMztckTJ9LI4cNjGS+2BZidjcx6sn0aIqkRENXDMLJm3TpavHQp7Sst1VNTPZrT6aJoOPKksb/yjnnz5gU6EnxQh3PXvlrl1w" +
            "/dO12QmO9yu3oHApVmJByxhg4erE4cN44GDRzIzMW6A6590wkFoTGStZSQtw8h2Pr118jgoU1bthhOl1OkpqYp4VC4xCJr5u/vnLMQ5zRnJU9b" +
            "06HhqkXCl+8TMG5u9M3snpaUNltVtVuwjUtFeQUYIHKGDlUmnnQS9e/ThzUCbIRDtfq2NZlIGOPR4+HXL12xAnn7UBuWN92rxvYr0v9UWVM59/" +
            "/88/ewoZfvh8R0eCbNIeWkPX151v3+0xVV3OV0uU7Xo1EKBoMGSp0PzspSxo8dSwP79+feBLcRL1BnsRNMuZW8w8EvaC3M4C1ftQordk1s3OTx" +
            "eFTN4aBIOLzINKwH593j4+1KW5LC3R50yLsScgwLCwuVhCA8eO81iqDbnS7XcboehX1gIf2pd48eytiRIyEQlJmRwedCEGRcviM1g2Uz6uANAH" +
            "RQaVkZL9FetWaNVbJ7t4lCjampHqFpDPwXpkUL5t015ykJfF5entmWYd3DUgAkcWZLQQEzxOfzOUNu9TIS9EtVVYcrqop178ieMbAbZvagQUpu" +
            "djb16dWL0jweBgEFK+BG1p2Nw96ArX1Ii//7Pp9PppfBjcPEDoSvMhjksiwbNm7k4gwo0OzQNBUlWk3UDjCMdWTRH9wh43ms14fAT4u7xdQJqN" +
            "MIgCS7SoRQDBp1wmSTzJstyzzbneR2YZOFqqoqSxHCSE1LU/r37i0GDhgg+vbqxVumI6QKgZGJoADJLhRNpXYJ2/IxgA3hkjmFABQhbFTh/G7n" +
            "Tvr622+tbSUlFmrymJalpqSkCLfbRaGaUFgI5R2FlD9v/fSzxRLsQ63uDwsBiJMoKChIDAugO+73ZTs0bTrkQhEiR3M6KBwKccgVW6LEt7kXfX" +
            "r1Et26dMGLMtLTObYAg4wTU+IZOnIRSC2KB2kgMPA44IbC8ITPXlZezqDv3b/f2rFzJ4pno4Q+b8iISCAqcuiRKK5fhIU5UV1f+Mg9/o3y0nHg" +
            "2QikTkadVQAkCVS4xLbnMhwKZn5SvOlEYVkXm2SdpwgxxOV2qwAOMYVQTQjDgakibdoF4N0izeMRvJO2YVDP7t0Fp6rVEQBFCE7A2LVnjwX1Dl" +
            "VeyZtlhKxImDewUjRVVdxJboLvDkEKh0KGaVmbFRJvWEK8PDpr6EoptLDsUZ69sLCwUwJ/uAhAgsBQ5L7btQKEYd2O4iF6WD/bsIyJQohsQTTU" +
            "4XSqsdQu2AUx2yAajXDufVTXsSPuAVtnWDGvQjg0TWBDS4fDGRvrNQwBsSElGomgcNYmy7I2qkJdqrm0d4b3ydpct00bNmxICGxnp8NGAOrRCq" +
            "JuxIwForh4iKWY/cKR0BihKINUVelvGGZPRVF6m4ZpqZqaoTlieXiUePz4Vu1RnQzdKFNURZimWaKqyi7DMLdZprnV5XSvFqayfXhWbcBBiN4V" +
            "FRVZnb23HykCYCfhi2XJKHEAjIa0h7tHDy/vouUyBztVt0fXsepHZsXrpGluihihoB5WtmDX7dDu3RUN9WIYp/Hau6bf77cON9CPJAGoVyCKcn" +
            "NFzoYNeLdyDkId+zCOH3itwxrwI10AGiLBgRv03mnTlAaLJxUWEqZg5cZLRxLQR+koHaWjdJSOEtWm/wc5cL3SWVkbSgAAAABJRU5ErkJggg==",
        // 256px
            "iVBORw0KGgoAAAANSUhEUgAAAQAAAAEACAYAAABccqhmAAB6MklEQVR4nO29B3wc5bU2fmZmm1ZykZvce5cxNrgAxoVm4wCmGAkSOsnlS7m5Hw" +
            "kBnFCkJXRC4J/7pVxuQhIgASTTbLCxabbBGDds3HtvcpNt1d2d8v89Z+Ydz64lWZJX0mo1TyJWXm2Z8j7nPf0QuXDhwoULFy5cuHDhwoULFy5c" +
            "uHDhwoULFy5cuHDhwoULFy5cuHDhotlDauoDcJFgGIZkEFF+fr60ITvbvr9D16+v073ekJ1tON5r5OfnG/wBEn+8ixSBKwCaHyTDMCg3N1fOyc" +
            "mh9aeJreM/oVCIHxsKeXl5svUrP2ZnZxuFhYVUUFCgSxIfiisgmhFcAZDckPLy8qTs7GwJRN+QvcEozC3UanrDw88+20YyTsgRVcnw+4L9I5GI" +
            "JMuyoetab4/P20uLRg3DYuoZX2YYhuL1SmokuluWlV26rks+n88IR8q3+TxaqSG11Z+bMeNkTd+fU5CjDF0/FMdsrF+/3giFQhAIrlBIUrgCIL" +
            "kg5eTkyEOHDpU2bNiAnfUMshcUFCjbjx5tffx4UT/Jo/QkovM0TW0rSfL5pBuyQcYwSZJkIsPv8/uDhkU9WZb5x+Ridbfd/Juu6/zDByQRRcLh" +
            "ciIpbBiGLpG0jmRJNwz9O0XxnCCitYaq7WnXLmt7vw4dTuXm5p5xzDk5OYrjnPDBrkBIErgCIAl2ePCzKsKD7Gt27Bioy8bgqBY539C08yRFGU" +
            "JkdJZIyvT6vCTLCsEkEIRV1SjTi58zrCcBgwySakk8vBL/syBLssxKg0Tk8XjN52SZ8JyuaxSNRPHxxUTSIUPTNkqKstar+L6TdWnT8L59t8QL" +
            "BSEQYLa4GkLTwhUAjQ2DpJzCAhlOuVAopDr/lJeXFwxnyNm6RuMM3ZhARIOJaKDP71NAOF03SNNU0jXeoQ0yDN2wSC0ZwgA3ZMtZl8j7i++y9A" +
            "OJhYohmbqFxMICVoYsyYpMiuIhWTa1iEg4AuJvIaJNkiwtkhVa7C/V14dCofK48/bA6ViYk6vXWki5SAhcAdCIpM8hIuduyDv8/h0DI+HwFMOg" +
            "8WTQKFmWenp9PnCbNFUjVVWxnWtMdGtnZrI7duiYG8l/spT5OFMfWkFtUNX7xGdCEJindMY5Iv5gCE3DEgyKx+MhxaNARlA0EoEQ20MSrZAk+t" +
            "Ln988b3i1WQ8A1KSQiVxg0DlwB0MD2PDz1zgX+4HPPtTL0yssVWZqkafoUiWigPy2gGLpBajRKmqoahkSaTXZzK3fwW4p5FKTWNM1+1K3nhFkA" +
            "0uL1iqLUwgNgfgZ/rvUdpu8ApoD5GYB4jD+OOCEDieAUCori8Uger5ckWaJwRaVmEG1RFHmephsLJDnw+QsPP1wSIwwKC8n1GzQcXAGQYBiGIe" +
            "Xn5ytO9T4vL691eVCZJBPdoOvGVV6vtztIBcJjhzfIUB2El6sjOwit4UdVmeQw8WVFIUWWKT09nV/Trm1b8vt8/J6unTszUfGeYCBAWZ068WfU" +
            "JABwXEWHD1N5ZSV/LoTBgUOHmNjhSISOn4Dfj6isrIw/V9c0kuBghHDAbm87G6sWCjhqWyCQ5IGGAIGA44pGo/tkWfpEJ3o/WK4tCIVCpxzX0J" +
            "Ofn69Jbh5CQuEKgAQBji3KyaFCa7fHv/tcOHysYeh3yyRNVbwKkx4OM1VTsTXjR3bu8PwLO9skJg3IBwEBouFvPp+PMjIyKLNNG+rQrh21ad2a" +
            "HzPS06ldZiYTL5iWRiAVNl6xS/NX4PNqIL8AqAoSi/fY2oUk8bGUV1QwWY8XF1NpWRkdPX6cTp46xY/FJ09SaWkpRSIR+3PYBFBgApifh/My4j" +
            "UE61p4FI8MxyYLuqi2TydjriTJ/9i5cs1S4SDNKShQyNQKagyHuqgdXAFwbpAKCgqg5iMJhtf1Q8/mdSeSbyWD7pBleTh2RWunB/sE6WN2eclB" +
            "+Gg0yr/jfa0zMqhD+/aU1bEjde7UiTp16MA7fDAYJA9IxY5BnV/PvgJLS6hGHT/Dtq8O1b0Pj2J3B7HFv6GJqJpG5eXlrCEcPnqUDh0+TEVHjt" +
            "DRY8foVGkpay14vdfrtQUCC4N47QDCwCDZ4/HI0AxY29H1NSTR60T6W8/PCO2zjlEqLCyUc3Nz3bDiOcAVAAlS8x96NnSVRNIdhkHX+/y+1iBk" +
            "NBKxdzfJwT5BevaUw+7XNCY0dvceXbtS3169mPQgP4QAhAGA14kfmziW0++M3xsIZzgCrd+Fj0H88PGqKpMfQgDCYMfu3bT3wAHWEiAw8DqfF6" +
            "FM+UxhYP6Dr53X54OtgKjCKUmiDwwyXn9+Rt4n4rWueVB/uALgHIifl5fnKw8ot8sy/VAi6RKP10PhyjDi72p1O72T9FDXO3fsSL169KD+ffpQ" +
            "xw4dWK1n2xu7KtR/B9nFZyQznEQWQoHNAOucYC4cOXqUtu3cSbv37qVDR46wWVGjMLA0A1mSPf6An9Qo+02+1nX6W7BSeyMUCkXwOlcQ1B3JvZ" +
            "qSlPi/fuqpLE1Rsdvf5ff7hmkaYt5h3rHMLDzLpq+C9GmBAHXr0oUG9e9PA/r2ZbXeJ5xgDsLHOwCbK5zmiBAIXg9yBWS+JjAXtu7YQZu3baP9" +
            "Bw9SBZyP1QsDKAasFfj8fklRZAqHI+skif6paJ7Xn3nkkSK8yBUEtUfzXl2NZOOLMN5/PfXrrDQ58BNDkn7s9/uzENeORqNaVd57XFgscNj0aW" +
            "lpMaTP6tCBbWEQXtj8qUL4ugoEXAcIBFyHonhhUFHBf4cwMKqJJni9XgV5E+FwuEgyjL9U6JV//sMjzxSJMKLrI6gZqb3azgHw4gtP8wN5eZ08" +
            "Qc9PDcP4sc/vy4pUhknTtRg1P2a3hxfcMKhLVhYN7NePzhs6lH/nhR5H+lQn/NkgdvgYYaCqdLCoiNZu2EBbtm/n3/F3REHitQJhHiiy4vEF/P" +
            "ATFEmS9Be1XP3Ti6HQ4fh76SIWLXv11VDuirLanLw8X++Acrsk0RN+v79buLLSJL5BinDqCRLDXkecPOD3sxNv9MiR/Ij4PAjvkr4ewsDr5XwD" +
            "OA+Xr1rFj5XhMOc5wK8QIwjMdEUNgsAfCEAj2G8Y9PiuSu2NwlAo4ryvDbuCmhdcAVCNuv/Qs6GpRNLzPp93WCQC+12tkvggNlT9zLZtaXD//j" +
            "Rm5Eje7ZGgEwlDU9Ddnb4eEOSG89Dn93PCETSBZatW0aZt26j4xAk2DSAkqhQEisfj83kpEomuIzIeen5G3lz83TULYuEKACu5RCTwPPBU3jCP" +
            "rDwve5Sp8DdFI1HNGcYTxMduD4dd+8xMGjl8OBMfCTrQBCAQsA5FzNzFuYGzF2ECeL288yPhCIJg1Zo1dKy4mJ2G0ArOEAREutfnVeCX1VVtrq" +
            "prD734SGhd/D1vyZBauncfnXVgHz787MNtJDn9V7pOD3k8Hl84XMmqYryND3IjsQdOvUtGj6YhgwZxJh7sfpDftesb9H7xD4QA/AHIRNy4eTN9" +
            "vXw5Ow09wmF4po+A/P6ArKpqRJbpeUMv+91zM547Cd+A1cmoxVYgtlgBgFCRCOtZ6v7Lfr9/YEV5ORYPcs6tPFozPx7khv3ZNSuLxl90ETv2Aq" +
            "atyZqAS/wmMA+w8/v9VFlZyQ7DL7/5hg4UFbEfBkLCLoYy38P3NC0YxD3bQmTcL8wC51poaWh5AsAwpDzKl0JSSP9Z3oNdMwIZLype762cdx+N" +
            "qJIkK+K6mDX4Oi+wtm3asGPv4lGjqFWrVhyiwt9cNb9pIe4BQq0lJSW0ZMUKdhieOHmSBbS4hxaQRqB5vD4PF0lFo2+VVpY+8MfQCwfyjDw5RP" +
            "nwQLYobaBFCQBnOOihZ5+4VSLpRa/P07WivBxGZqy6T0QV4TCrlKNHjKCJ48ZR29atWQuAsHCJn1wAyUFq7P4nTp2ihYsX0/LVq9lkS/P7Y/II" +
            "zBwCg9KCQTkaUQ8YZDzw/IzH32qJIcMWIwCEmnffww+3aZeZ8TuPz/sj2O3w7qMsVbyOM9TwvK7TkAEDaPKkSVxWy7a/qrrEbwaCgH0EXi+XMc" +
            "9fsIA2bt1qRhN8vlizgAzVjBb4SI1E/3q8uPRXrzz33MmWZBJILcLRV1gow+P7q6ceG6d4fK96vZ6BFeUVZ3j3AeSlIz//igkTaHh2tp3Y49r4" +
            "zc9HIBKH1qxfT58tWsR1B6i/EK9xRgvSgmlKNKpu0dTIvb975LeLESUocFR5pipSWgCgRbVoo/3Qs6H7JUl+QZIkTzQSOcPJB2cecNGoUXTlhA" +
            "mUHgxyXjrQ0rP1misEyVF/UVZeTp8uWkTfrFjBz8F5qMc5Cb0+n2IYhmoY+oPPz8h7OX4NpSJSdmULNe5nM2a0z8hM/5PX582tLK9gL5BVsBOz" +
            "6/fu2ZMmT5xIA/r1sz37rp2fWv4BkH7r9u00f+FC2rVnT1XaAK+NQDAN+R8FpcVlP/3js88eS2WTICUFQN4XeZ7QZSH1F0/+ZozfF3zD4/EMqK" +
            "goh60f4+GHao/WWuPGjKEpl13GeejY9V11P3XNAmgDqDWY98UXtHjZMm5lFucbwCu1tLSgR1XVreFI+e0vPfr0MrGmKMUgpaq9/+CTefd6/N6X" +
            "yaBWkUgY4b0YRx9UQtj6106eTIMGDOBQnxvWS32Ie4wQ4eatW+nD+fPZNwCTL9Yk0FWfz+8hiUrUcPT+Fx4NvZqKfoGUEQAo9hCFHg8+lf+Sx+" +
            "e9H+n7mqbZ9r5oQ4VdfsSwYTRtyhRqlZHBJoCr7rcsgOxB5A6UltKsefNo9bp1rB2INSL8AgqAtm6R6MsvPJL/i/i11tyREgJA5HU/+OCDrZSO" +
            "rV/2+fz3lpeVaYZh2F5+ofLjEer+pWPHsirohvZaLnQrZAjT76ulS9kswHNOkwBRAkmS9GB6uhKJhF/Vjpy6/4UXXihJlVqCZi8ArOou7SczZm" +
            "S2ahuc5/f7R1eUlUVJkswZVhb5scuj+870a66hvn36cANLwPXwt2wY1m6PRqs7du6kdz76iLsUQTtwmgRkGNG09HRvOBxeXnKifMqfn322WKw9" +
            "asZo1gJAeGd/+cSjI32BwN8URR5ZWVFh2/vi5NDjHkk9N0+bRq3S09kEcFV+F06A7DABSsrKaOasWZw8hFkKgOHwCwTS0jyapq+KVFb+8PePP7" +
            "mquUcImq0AEBf+gdBjo70B3zxZkTMxaUbCtEyHvY8MvkvHjKGpV15p99l3ye+iJpNAURSa++mn9NWyZZxRGOMX0HUNk5x0TS+OVkamvJj32+XN" +
            "WQhIqUB+gyhTRXKPRX6EdtB2Gjb+jd/7Hof5UDoKuCq/i5pgWERHiTfChO/NmcM+ArRt1x1CwOPzKRJRsxcCUnMnPxFlRqIRtIyW7ay+SIRtuN" +
            "xp02hg//5cuefu+i7qbBKkpdGWbduoYNYs9iGh6YjwC2D0us/rw5pr1kJASjnyh8Mc2rvt5pupT8+evPO75HdRH+i6zprAzj176F8zZ3LI0JlC" +
            "nApCQEoV8qPaq6yignp1787khxCAMHDJ7+JcoOs6kx7khxDYvW8fpaelcbVoKggBKdXIf9ctt7A3F2aAS34XCRMCPh9Hj/759tspJQSSXgCIWG" +
            "ttyY+GEPD8u+R3kUjoSBDyerkhTG2FQHPIE0hqASAu4C+eePQ8f8C/0DAoM3o28iPM55bvumgA6Ogx4PHUKAS8Xh+WX3G4MjzxpcefXJvsQiBp" +
            "+1Yj3xoXbsYzMzI9Pu+/ZFnhUJ9LfhdNBRldoVWVNxpsONh4sAFhIzL/Lsu8RmWF1yzWLtawGEqSjEjKA0P6NR7z8vKCGgXm+by+88IVFafj/O" +
            "7O7yLJhIBsCQGsUaxVrFmsXaxh55pONiSjABCTePUyH/0pEEgbzbX8DvLDu++q/S6SSQiEHREnrFWsWaxdrGGsZazpZDS5k04A3HfffWZ+/28f" +
            "fymYnn4XCnswF15ceHj3RZwf3n7X5nfRlEIgLRA4HXZG5MnyP2HNYu1iDWMtc0Pa++6ze1IkC5JKACB08sorr0R/+cSjdwfSAveXl5eroqqPB3" +
            "BqGmf4VXXBXbhobMhxGxLWJtaonW4uSV6sYaxlrGmsbazxZLpTSSMArCYL6v1P5o3y+v1/VFUVTlWzsMfK0UZuP9J7keHnJvm4SAbIlkmKNYm1" +
            "iTVqzic1gTWMtYw1jbWNNZ5MTsGkOBDhIJnxzDOZPkUukCUpqKoo6bdEqTWTD4U9yO1303tdJJsQKC0r47WJNYq1ijULYA1jLWNNY21jjSeTUz" +
            "ApBIBw+kX1yv/1+f190MPPmd+PQgyU9KKqzy3scZGMkGWZ1ybWKNaqs80c1jLWNNY21rjDKdjkaHIBIFImf/HkY/cHg8Hp7PEXTj+L/GjmgXp+" +
            "d+d30Rw0galXXslr1ikEsKaxtrHGsdYtU6DJ/QFNqobkGYYckiT9F0/+5iKfN+0rXdOQcsl9/KD9R6NRapeZSffdeSeHXMQUXhcukhWGNbUY2Y" +
            "KvvPYaHS8uJu/pkeWGLMu6rCgUiVZc+tKjT38jONBUx9tkbIINlJ+fL5VmZKTJavkaRVH6RiNhXZJkmZ1+Vv71vbfdRn169OBBna7H30VzSRlO" +
            "8/tp59699Oq//sVagFjTBtKFfX5Z07Qduic4PKO0tCI/P99oqlbjTWYCFBYWcmtlI3zqv/1+f99oGOO6TH0JD6i8Qvfefr16mT383J3fRTOBLE" +
            "m8ZrF2sYZ52MxpU0DGWseax9oHB8CFJjvWJq3we+LR3GAw/R4z08/s3S+GdqBvP1p3uz37U3NCT3U/qQJZOK/HjuW1jDV9OlNQ4kxBrH1wAFwA" +
            "J5rkOBv7CxEDzcnJ0R94Ia+T4vX9dyQahf1jz+pDCAUTe6ZdfTXHVF2kDgTBxei1+B/na1IFWMNYy1jTWNsOH5aMtQ8OgAvgRFPkBzT6F2ZnZ8" +
            "PBZxhh4//5/L5OWjRqSGQO6yTL7se4LrTvRgdf1+nX/CF297PNXBR/TxUhICF7VVV5LWNNO+cMYM1j7YMD4AI4AW40+jE25peJaSq/fOqxqwL+" +
            "tPmRykq49WNU/wkXX0zXTZnCgzvcph7NH4L4AKI6m7fupKLDR9klpuuniY7XYCLPiPMGU+vWrc54b7MfQxYM0ux582jRkiWxcwgNQ/MFAkpluG" +
            "Ly7x/57SeNPXFIamyvP7WjjPIy6VtZUfqqqrn7i5zqHt260Y9uv50vDpZG87/1LRuCwAjfbtm2k7Zu30Vz5i2gk6dKqn3PlZeNo+nXX01t27Sm" +
            "VIFhrWVsaH994w3au3+/2WEYmhEZusfjlXRN2xFMNy6g41TamFEBubG9/qUlxsOBYLCfGonoQvUXZ3rVxIncgx0XxiV/8weTX9fpqyUr6LmX/o" +
            "feLJxNpaVlHCc/nSAj8b/Fz6dfLKbC9+bQiZOn+O+pYA5IVmgQaxtrHBBnBQ6AC+AEuNHYUYFG4ZmV7GA8+MSjAyWff42hawpyIsyIn6n6w1t6" +
            "/dVXu17/FALIu+DLpfTPf79DkYjpAHPaweikw7ugg+RYD3jNZRMuplumX0NtWrdKmbHtujWR+IOPP+ZhpA5TgAeQSrKiGZHw8Bcef3JLnmFIjZ" +
            "Eg1ChXdUNuLudB6LL8B49H8Vknzdl+mNjbuVMnunLCBDYDRLzURfOEM6S38Kul9M9/vUPhcMT+myByj25d6J47bqYJ48bEvB9rA5rAgi+/oWUr" +
            "v+PnUsUxKFlDa7DWseax9i0fh2SOJVN84AgulcWZBkeDs42dGoWF2q9+mzfZ5/dPjoTDmmQ5/gCoiFeMH8/SkFN9G/qAXDQYnCTFzv8PkD9ikl" +
            "9RZP77gH696ec/vpN++V8/okkTLqY7v38jzfjlj3nHF731wAm8tqysImUcgQDOAmscax1rXjQT5b9JkgJugCPgCjgD7lCzFgCGIQ1dv974+f/3" +
            "c78h0x+QC20YOt9NOP6QL42iieHZ2e7E3mYOp2r/xaJv6F8FH9g7P2xfVdUoe8gAuusHN9HFYy6gzp06MOGDwTQ6/7whNO6iC5gQ0BCEHCkqOk" +
            "IlpeZMx1TQAOyqwcpKXvNY++CAyHIFN5giMv0BnAF3wCFqrgKgwHL8eUvafT8tLW1QFI4/S8fnFsteL02eNCl2DruLZgfcP7FLf77wa3r73Y+o" +
            "rKycn/N4FE6GyR4ykG7LvZ769O5hq/TO7L/+fXvT5RMv5s/CLgmhsWLVWvpm2Sr7e5JNCBjnkMGI88TaBwfE0FFOE45EdHAFnAF3wCFqQDRYOa" +
            "LV8ECf8fTT7TWKPhOJRODal+Jr/Lt27uw6/poxxOJHK6yFXy6ld2Z9TKdOldgFMGLnvy13GpPfmQ0o3o8fv99HuTddw69fsvRbJkhpWTkdKjoS" +
            "8/qmghFHcpBWjjuH2joqhe8La3/0iBE8hhzOQd4IJZLAFUWWn5nx9NOzc3JyjoNLDRUWbDDpglAGDjqqVfw8kBborGmqhpCHuShUatu6NU0cN8" +
            "5Mj3Qdf80WTARZpm9Xr6P3Zs+jEydO8a4PQKUfMqifvfPHk1/8LjQCePwnXzGe0oLmsA1Tg/Ak3S4vIXQJAWcdO85fRC9qqw1gzWPtgwPgAme9" +
            "igxBTdXAGXAHHGrIsKCnoXd/1Yj8Z7iyEhkPCs4QJ15ZUUETL7mET9xZJOGieQEkBRGwa69ctY6OF5/kBBfh+BvQvzfdceuNTH5hJlS3k4sQYe" +
            "tWGeRRzPXQ1AVCRlztggBCmpu2bKd1G7awuZKWFmDzpV1mW/t9Z9NYnBvh6JEjad4XX/AkYgNagEEKOCPJyn/OePrp/25ILaBBBAAkFlf7/fax" +
            "nwczMtqXl5Wx518U+0D1uXjUKNMB4pK/+Ta+YIedQV8vXUk7du3h8B3sfWgAPbt3o3tuu7lW5BcwHYBNb+cbcZpKeXkFrVqzgY4eK+Z/Y9OCwD" +
            "twsMh+D9Kbc278HnXq2L7W5grOFxwAF9Zu3EhHjx9n3we+WtM0LZie3r68tBRaQL5VLaglvQCwJBVX+0kRydz9HdV+ajRK48eO5VbK7u7fPCF2" +
            "OBD7m+WrqfC9uXT0mLl4o5pGHo+Xk3gE+esi5M12ME0Hw7F7g5yr12ykbdt30cefLuLd3gkIQHT3MQwz2zEaVWn4sME0+sLh1CojvVaaAD4TXA" +
            "AnCmfNYqegJYBkoQU88ELen3Jzc480hBaQcAFgNTtUKWLckQYJVlaqSpLkwYWAati1Sxc6b+hQN+yXAuRfuuI7euOt96n4xEne9eEIBLp2yaK+" +
            "9SA/UBmO2F7xpoBkEbaiMkxz5y/gtGQA2g2nqSNKYQ8DNUizSnwhDJauWM0/AEwC4duoSQiIsCA4sXj5cio6coSFAGsBuqYG06FBl95BRC/m5+" +
            "eDrwmtkU+s8W0W/GAYoo+IfhgNh2N2f/T8Gzd6NPf3c0N/zRNiUS9b8R1n+Qnya5rpAAP57/z+TZSRkV5n8uP9q75bT5UV4Sbz+ofDEdq4eRu9" +
            "N2sekx/nAHJjp+ae/0S8fnt070oXjMjmc8dxC38IftZv3MIakTinswFcwGeCG+CIs2eAxaEfglPgVqLzAhIqABCzhIpS5qUfpKUFh0SjUS74wR" +
            "GLBp9DBg1yU36bMbCgly5fTX9/YyZX9bHdrpvOuu5dO9OP7rqFPf/1seWPHD1O734wj1XvxvT+G9axwtZ/54OP6Yln/5tmz/3M1nSY3FYBU/bg" +
            "AfSL/7yXQr/5v/RfP76brpt6pU1Y1gwkib5e+i2t+HZtrdOYRYowuAGOgCsiIgAOgUvgFLiV6LyAhF7l9chcMuek/0zTNFtUccijspIuGD6cMo" +
            "LBRov7Oy88whBIQ2jqeHJzhVBlQf6/vV7IVX3CsYfdsWePrnTP7TfT4IEm+etznTFhB/fJCRFSbIiUYMORw7B//yH6fNES+mzB1zGvAfFxfqNG" +
            "nsdqPfwaGek88JePZ9o1V7DfAoLD+lB+QPnz6AvPp/bt2sYkStWUIgxugCPzFywwOwnjfebfDHCKiP4hOJZ0AgB5y6HcXO3hZ/ImSYrvgkgkDI" +
            "+FIsIdmW3bcrijseL+HEIigyoqKjls4/N5KZgWsJ63Qjtu5UGtriNZ1wtZeYL8gMfy+vfu1Z3VfkH++t4vmBEiuQZr5rzsQXTRmJH2axIlAMR3" +
            "eTwKazFvzfyQsw6x8wqy4jiwo4OY4y8ZzUlKHdpnnvE5UN2vufpyXmMff7KQhQlnMX67lvr16UXXXH2Z/doahYCVFwCOLF+9mhvicJQFNQKRsO" +
            "7zBy4At0K/Di1IZNOQxGkAhYX8oOp0X5pfkaNRdlbwgJ+wtfu3bdOmwTv92E4qQ+fdaub7c0gnjWCH/PCuW2hA3z7k9fi5INuQ7OREF9VcS5Hh" +
            "tmTZKi7uEeTH4gT5+/XpSbfdckOM2l8XojqJsf9gke1gw/MD+/ehnt271vkza4JwTKI4ae/+g/TBh59wJEN4+J3knzBuNA0fNoQzGUWDEufxis" +
            "e0gJ8uHjOSzQZ+XkamX5ROlpTU+tjtvIA2bWhw//60ZMUKLhrivAAi3eNRPBVRug91VoJrSSMArPCE9psnf9MlIknXORN/hINjzMiRpCWgx19V" +
            "O0xsWikkuELbd+ym1959lco9O62uBwa98cluCgYDNCb7crrsgmnk9fjQmAo52DV+bksEZ+JZXmrYtP96+wNO8TUbeCALTqa+fXty7Lu+5Bevx3" +
            "th/8PphlAa73xMrEBCd3147fHZ+K633/mQ9uw9QAeLDjP52cbnjQPagcbq/vTrp1K7zDYxn1HV8bD/o3sXumLSOFq0eBmfgylI6rbRsTmlqsyV" +
            "VWvXOtqGWYlBknQdOPb0o08fTFRIMCFbsZhzFpZ8P0hLS8vQDR2JP3a9f59evahLVlZ8V9Q6QywyI+5/qq7xju+0Hzds/44q/FtJDpSR7MdPOR" +
            "0s3kHb92+g2V++RkvXf259FvsszvhM/A/PJwLNqQU2jguZfRzjlmVa/M1KemvmbDpefMJMeeVGlxqry8OGDKTzhg6y31fXe+u8BmgXhmQaoXFg" +
            "8Yuw4rlcK+GhB3BOh48co9f+/S6f1979B/lcRHgPGo0gP1R+Qf6zCTc8j8+4YtIlrA3U9/6KRDlwBZwR/QI4scbQNXALHMNrEzVbMFECwAz9Gf" +
            "o9WBhkdvth4EJAokHCniv4Bpj/Z+kqfjyyYu4kVi9BfOeJssMkecPQ8/lHIixohQK+NCqtOEU7D2zkD4IHmz2ulsR2/vBnxjmlagMnyYUUr6oF" +
            "tsgdTxZhIEgM2xjhsC+/Xs67MnZM3D92SOk62/wgydhRI+z31desw3uLjhzjmLvIr8d1QUQB5oV4TX0+V9jz4nP3HThEr7/1Htv7TFovx9vt9v" +
            "MXjhxGN02bwuQXnYjqItigwifiXuJagzMxn2UYiAhgwd5jhwSTwQSAQwLq/0NP5o3w+nzZ0ahZ8itCf52zsqhvr15m6O8c1TnkmqNnnKqpTFyo" +
            "omBx9tABNKh/X3b0ATADOrRvx/a9GYqw9nSdKKJG+PkdOw/Qt6vWcSx3775DtGTZt6cdUZaNiCYVHTu0q9MiiN8tato14ivianp9Q0PYxiD48h" +
            "Xf0fpNW2nt+s28K3M9v4YQtEG9enaj7998HdvFWKjn4vQT57pl6w7avnMP/y6OAc4/+ADE6+py/YVAEu/Zu+8A7/g7d++jNes22Rl80WiUq/D6" +
            "9+vFDjsINeHoq2sSE5zNH378uZ3gZh533a+LSJgDZ8CdI0fN6w8vIbgFjlVQdIQkScsS4QxMmBNQk4z/8CEVNBrRhfMPknVQv37szKhv2q9zoe" +
            "BGvvfRHFIyitFEye5o+NXa1tSjexfq2Lo7DR8wls4fPoSFgeXvj/k8c0c2aPvuHTSn7Avq17cXfbb4c/rsGzPji4RZZUh0Ut9G0y6/mTpldiVd" +
            "11iDqOk4+e2Ouw51ctfufRwSQgtsoQ2wKq3INGzoQOrWJSvmujSFIBCEgToMGxYqv2jEITL8RJz/rh9Mt23++vbqcwoNkBJptCLcBqC4Brv/aY" +
            "Fu1LlwB/+Gjb967UZav2ELrd2w+fT5qBoLmbS0AE2+4lK66vLxtrrv9H3UBUiIQnIUIAqisJnUB6JrELhz4NAhbpd+2hnokSuikf8gomWUAHgS" +
            "4fx78LkHW+lR6booqsAczj84cZDimKgBH/hMb0AlucO+mOdL6QBtPLSJNuzz0eJly+mWEz+gLQe3iaOs8rOUQDkdLt1OBe99RFsOLCdP+/1nvG" +
            "bxxnepX5/elNXueg7vilyCs/W+37ZjDx05eoxJxDvPrr1VHgN2UcSX09OD1LVzJ1athanUWK2wxPcI8r9ZOIvr8LGIYY/ieaBb1yy6985cJr8d" +
            "KjsHtR/vPXDoMAsbaBpOswh59NAIOnfuxJ2DnMdZ0zkIAu/de4A2b93BkQs8AuaEXp3PB1mKbVpn0LiLLqRrplzOggbPQ2+Fj6M+1x33GvY/Uo" +
            "g1XWPNAtrj2Y69Kpj3Q2XufLNyZYwz0OSYdB0490Jubsm5OgPPSQDkmllJmh7NmOAPeLPC4UpdkiRkA7IE7NOzZ2Kcfw7iabpKsjMbUoxdxSs8" +
            "EVIztlPhZ69Sq7bVLU6O/xF5K+hUdCMtXFlMsjdMSlsz98qpAbC3W3xNDR5d9t7qOkce4Mz6cO7ndltrwLm7OZNb1m/cyj8ABMDVV02k/v16U+" +
            "+e3WqVR54IiESeL79exp5+qLA4XmGygYzt2rXlJJ9BA/qec4de5zl9t3Yjq+QgoPCcA3DUzXx/LpfcQuPo3q1zjck09o6/7wAX7sz79Et28Ilr" +
            "De2L7WcrZHft1ZfTpReP4iQdocmIe1Kfc8G1wu4vOh9DmFx60XAaO3pEzDHWxxnYrUsX2rlnDwtk/EnVVN0fCGSFK+UJRPSR4CA1hQDIQfifKa" +
            "XmyLIfT5nqv7WoBvXvz/aLo/tpYhAv8Cw7n3/1RCnq2UXHK8/+fjgJvR32kqF5reccTR9kkFqlA0WHuL0VdmlEBao6Dyygr79ZSa++VshprCIn" +
            "XLS8xrXAIodjUeSU299jxZ1ha7/6eiFltm1DP7wzl30TjaEBQHAtWrycXn/zPS7EEU44oE+vHpR70/fYTEL227k4+5xw7vYAyB+v5mPBo97+qy" +
            "XL6dabr+PnqhOI+BwIkr+9Vsg5+KJBh4hoAFiHIDk+64rLxtmxfsXhK6gLnMcCM2/O/AUxJgZqIiA8nedb18/HMYND23budKYU67Isy+AcBIDg" +
            "YKMLgDj1f0q8+h8MBGhA37682BOV+RcI+M2WsYmErJMkh894WizIeQvnklftRLnTbjR3ITlWRcTr4C3/xxvvMPmFNsAfbZ03SH3L9GupS+eOvK" +
            "sVvjsnJsSlWd+F18OW/Os/36YfGrk06oLzEnuuceeHxBsQp+Cdj+wdXwgAdO+9544c6tOre0wkI1Hfjc9CZqbIK3Day2bozrw+4vnqvhuCE2o+" +
            "4vpwEosQongPfiBMcqdfQ+cPG0xdOneyP0tJwPnguq1es+GM55FvUps6gOogfGjgELgUbwZIJE0B93LP0QyotwCwVQ+t1UR/wNO5KvW/U4cOZm" +
            "HDOVxo+yJKxHnYEy4eS0t2baGGh2kqyOknaFfRWjKMG6wEFXYG2IDd7CQ/IBZh56yOdON1k6l/316U1akD/71vn540YvhQKi0t54YSyCEH6U97" +
            "jiU2HyAE8G/UlifKFBCfg8dt23fTU7/7I2skYpcEEfE7VP27bpvO5E/Uri/gJMVFo0dyVEFTzTwMrJsNG7fSx58s4utZZfsx6zOw03+3dhMTv7" +
            "IybGtV+GyYMKK7EMaMDR7Yl7p17Zyw8zAc92Prtl00e66ZU2JqvjqbFyOGZ9uvrc/3iigaONS1ajOgczTiwZihD8/FDKi3ABi6fj1fAV3XrlSU" +
            "qtV/1DWfqwAARDyeSyZHXUpfrfqElMxD4q/VOvoSAsmg4lPHqPjEKfYUaxoy1Ux7ceHiZZxUIharyI3H7omkENjzcGI5FwCECIZiAAP79+YQFM" +
            "iIPHLEqbmphqpyjvpfXyvgc4cmkIjogPgMEAlhPtG2GxDfO2RQf7rj1hts8jcE7BTatAD17W3G+gWKrV3cPmYeImqFZiWJE5LQh2DWnE8pXBlm" +
            "p5v4TCF4sf6gdd19+3S6cMSwhOSgxAPXBjb/hk3bYtKI8f3ZQweyf0E8dy7fAQ5VZQYoiiKH9fCVEACCi40mAPBtoVBIy8vL8ZUauqX+G0x+Mf" +
            "5oYILVf47pk0ED+/Wj/3PLL2np5jm0af8SUjUsYuyeDdda/FDRUVbzr7/mSjNOren8b3jMEf/l5BmL/CDQD3KncRgr3lSId+xhYfbq0Y26d+tC" +
            "nTq1Zyfc7j372WMNwYnU27+9XsC+h9EXDI/5nLrC2X9hwaIlNGfeF/bniGM3u/dW38AzkXAKIzEQBA7R92bPZ0eksKWR7wEn3vHiYr7mX329nE" +
            "6VlsXUJOCeiCw+OFMvn3gJ9yOEIHbmWiRSiwLQN+CTL74y+wVY4cMxo84/p+zIqswAcOkLq2swb3dICmLO6VPAwVAoFK3vNlgvAfC4OetPj/iG" +
            "9lV4yq9q8NFaqb89u3enjlD/rU6niQAIjhP0ehWeI9inbyfK/+vXDesp5881+DwQ1hPftXHzVg4fIvQjbFhB/ttuuf6MDDZnIotzQQpgAWHR3H" +
            "7LDfTvgg84Ni6Sb9Bl9/U336esjh245Fa8ty7nzAM3HH37Z77/sR3nF338zL79VbfuTgSc5yuGv4pdHTvpuo1b2BEp2oCD+MCOXXvpf179Nx04" +
            "eJgOHT7CNfuAmRwjsaDE+UGTgKY0dHB/TuqJLyNOpP8CgJd+05YdLIiExoLjGDvKLAFOBNgMUFXmUlanTrRn3z7LDJBlcE7xevtG5KF9iWiT4G" +
            "TjmAD5+ThjPULS1KDf7ysvL1MRhBPqf+/u3U2VMgGlv6dDgOZ/OZarRah1ejuaOPJa2rjrWyo6vp9UDdKxfqm7ZwM+V6iROCd0fAExhdqMncps" +
            "f23u/LUhkPNvIsSFxKDv506jNwtmsRAQai3sXew2sJf5mtRBNWeb2FKNP1+4hN6dNY99DGLXxf0CaRqC/HbtRpwgFM439IVYv2Er+1GQEwDyO+" +
            "P5APIB4DgV4LHaVt4+AH8FfpBPgeIkcV4NqcFIksS+CmSPim5IWB9DB/WnQQP62d+fkGuI3Be/nzm1c/du8xqape6an7lXMRUCQHCyUQTAhg0b" +
            "rDurT+DFa3GUQxeKQv37nE7hPBcIMuOzDhzdRZ8tf4/VYXiIYYtXhMtI1aLnaKuKY6z5MwRJceOXf7vWzpDDje/bpwf9IPd6DpfVZ+E5PdfQBI" +
            "ybr6M3Z86mvfsO2pVqmLUHpyLGaPHR1uL6irRYMbQD5I9v4QXyQPNIFPmdpBeEd34ekoyWr1zDxIa2iCxJePIBoUo7AYHLwtcq6hEtx3HcMJ0u" +
            "m3AR9x90Co76JvOcDSJsiHu1dsMWzlewW4JpGl15+biE7f4CwmwEp7765pvT98gwB4qCg0T0ks3JhhYAIvz3wAsPpFMljUaXXwNrWKQwZmTY6n" +
            "+iQna4CLsObqHPV35Q87HVa/ev6T2nqw9xbnD2ffvdBvbeY/cXN/57ky9jT39NBKpOSMVHDgB0lhV5AcKvsnvvfh65hdgyBM3ZusyI7xTlvJjY" +
            "w1qLF1lvZtwdx4xZfXVp3V3d98Sfj/NzoHHAcQcH36mSUp76i9wKAZGsI8hvCw6LdMLJhoYj6elpnCY79aqJnDkpIIgvNIBEQ7fID3yzfBWtXb" +
            "/JSvAyd3+koos1kEiTg80cywwAtyoqKkwhRCSDe2TQaHDxxQdfLKtPOLDOAiDfcrt71TaDDZ/UWVNV/lZxoAO7dqU2rVolpPiHF7Ak06HDRzkp" +
            "RJY9VlsvM8cf5oCZbFMPB6AhkaF54E8lkuHCUInkuEiKVUqA6EPHDu15+s2WrTvNG28tViR84MbXRCC7MtCyfYGqUn6d/gHscOgxj11GqL5IOI" +
            "H2AcI6w4bVXTvOKItEWcUG+TF+S3j+YaogtVfE+euzaKsTeHj+2PET9N3aDVReXsnqPcZ9O8EluEJDscKQzjwE8dk4Zjj2BvTvQ1OuGE/t22eK" +
            "cJh9TRuS+E5BikdoL/ChHDx0OGb3nz7t6joNBqktWAhqGnOqR9eutH7zZlL8fs5ZRaswj8/bWVLbDCailYKbDWsCWLaGamjjA740RVWjtv2PE0" +
            "cVk6gSS4QqCYB4Xy5eRp5OauLCfhAAUT//SIpG5KvAUKYqX4q8cSzKDz76lAtMhBqIyjE0wRQVZNXt8mLmvXOJVkU6Z4wcO8od37+R/vZaAZ08" +
            "WcLCFZ+BpJdtO3bHVMrVtGix23I5r9XZFp/Rs3sXzjYU5K9P9974Y8fnQGvZtWc/O+rgJ0EuvgBn3Mk4P4qx4Z2fIwQlokht27ZmYkMbwrgw5F" +
            "GI1zgTfRqS+ALiuFBGjKnHEMoiUgNAQPXr2zPxu7/j+9nU7NWL1m3aZK8T+AG8Pq+nsqJiPARAffwAdRYAwtYwDGMC19I77H+Ek7I6dqyVelob" +
            "OD8D1XMJhayTnFZKhJ9qDwBJPzKVnIxwuyfsnnbIR5LY2ywq46q68WLhlJVX0NJlK2jVqlXs+BqWPYz69+9vhgF7duOEFednCCEAxxZs5v/9+1" +
            "t8TZFODIcYFiIEgPiOqr5XJGR98vlX7FwTFWrYpW53jOuqV5KKw94+ePAwHTteTCdPldLCr77huLiAHX+3dmpDPb027UXsEJrQtAJpfrp2yuVc" +
            "mw9zBynY8ZGMhiBZdRDXCNccUQpMB+KJxxb5IZiQMYm8g4aC0IrALXDM6QewOjLDD/ByffwAdRIAuOSFhYW6Gf+nIdhRDDLQOsOecNKhffuE2v" +
            "+AGQvWrR20gZtncKHR6WPXTrWnkuIASQYSmqxyUWvxrlm3kXdXUfXlhNilYPM+OOMRWrF8qdUg3aAPZr1Prdq0py7d+tEd37+JrpkS2zjSuSMO" +
            "GdiPgsE0tplZ4FrFJmI3r8m38N2ajWx/iwWERxwrdqtzKerBe2GWbd22k+P2wokHiM8UqnG1l9k6buykILbH66FbbrqGsySdVXTidY2x09c0vg" +
            "sOVEF++CtwLWGi/cfdt3AItaHD0eAUuCUmapl+AANmAJbUEDMfoLDO+QB1EgAi1liuDOqjeDx91WjUjv87DzAR2X+ASAFGDYABW72hM/8MmQnP" +
            "QsDyM+gVGaa5UGXPQLOfe1XHbVaYeeh//vp3WrlymZnHYPEB16aspJgOH9zFWYAgEDz88ZoTfscOc+v0a+hfBWbSEbBv30G2q5FRyIk0VVxrvP" +
            "b9jz6JUVehqiI1GdpAXSMneD0IAI1k1+69VPDuHM5WjEdtBr4IAYpzu/mGqZymi2KjeEHaWLt8dRCkXrd+C5WUmJoi1F30hgD57/z+jQ1Pfocf" +
            "QGywJ06dYj8A5wNEowa4WK4Pgkq4ua75AHUSABsKCy2XtXe41+v1hTVNk7imIlZFSUT1H7/fWqMXjx1J3bo9QvuObKPth9bQkvVzYkjoDOSdW0" +
            "agQXKgnCRvhSVnJFJaHSP1eBfSTsEGPbPBSE32N5KH5s2byyqwU7XnnU3T6GTxYVqydAWHEa+beoX9t/hrhwQj9FYAqWEGII0X/evvvm26yAw7" +
            "I+Nt45btHPIDhOqMst6hQwbUmvxC7cbrkUPw78JZrIXgeaEC1wSnN184/HAusOkz27amNm1aU1Ydhmk2JkpKy1jrQj4GehbAqek8zjZtWtEwK+" +
            "OvMeA0sbds327nA+DSgosR1UCq6Gabow0hAOz8f0nPZq8ozyk6bZd17tSJEglxweEUGjxgAP9cGplIEy64isoqSmjfkZ304VdvcC5AYr7QIMmP" +
            "8JRFEOtSSooo363i2sZxSaitUM8/X7iYik8UswCIJx1HBCSJKspLeVetSSXH7ojMM/MITGGLxQlTQHiincDf0Mvv1KlS015VVa6pn3LFBLsBZk" +
            "3qv1PtxsLH9F9O0bU0EPtyVVHtxslLuG9WUpj4+wUjhnEDDtQ/tG+XmZSkF9i3/xA9+/s/230EcH+crdChuaCnAITxufZHqCvAMee1w8riELKk" +
            "o/qosK51AXXTAGwngzHUmQDEDiqvl7I6dEiYA7A6BHxBGtL7Av59WL8x1K/bUDp+6jD/e8f+jfT1mk8oqp1ZSVZ7iF3edACi9RhagTmTZ2JfbZ" +
            "I7xmFphYwqKiLklT0U1c80E9ihYBB5/QG7AWl1SM9I57j3R/O+sEkI2x6FMVBF40OJSLIpKjpidlDy+EhVI7xoYV+fTV0Fac32YCrXuCP/HoJE" +
            "1DzY5x0n1ETWokjYASZeOpYG9OvFRT/9+/bmYz3jajdS56OzwXAcB0wbCD4nWMs1DA5Loi7jwpFmqXZjHbutZXfowFyzIyEiIYiMofh3XR2Bnr" +
            "qO/f7Fi79IkyrofPQvx/ZvtgTSqVV6OrVt29asc2+Ai2KFPawOvqbERYff8/qN4e8vryxhAYAmHqdt+LojNp3YfOTMQ0esWgDPHzlyzK7ui8l3" +
            "t0J/bdp3puNH93O/d+sD7N0kLdiKAoEgPyWERlXAazF4AjsxQmzYxUHy+Z9/yVl8zmskdn8OG4LImsbtvC69eLQpxBwJLdVNy4FfA12N5sxbwF" +
            "ELcd41mQ5Op9+kS8dy2TOIgnBe/Ovsa92I3vy6QnZcI0E2IfRWrVnP1wj+FAwMaRQhBuevpjHHwLWSsjLTESiRxPM2DDof3HzpgZcq65IQVNcw" +
            "oOGP+ANRkrLMNER02zb7l+HAkKGVKAdgPExbUjojRRg2vyJ7aNHqj2jFpkXWoI/6uwmd2YSsWhlmfXwn/3Bu/ICdV5AVnWygGqMQBTahOE6hFs" +
            "LePf/8C2jpklIqLzthaQv4XLTe9lOvfkP5tUK9r/aYDIM/H98HQLBgR0ZikOhlJ7575559nCcAQEVFIhA6+1xwfra5UKv4fHG8YlTW/M++5Jp8" +
            "kN/ZEdgJs+sOCGxWYiKUidDkwAF9WViJSTri+AWSlfDxsK8plrj1O04D92D/gSL+gYlwzx03223lGxLCEQiOgWvFJ0+ajkDdYA3AICkL3IT/t1" +
            "aOqroKAJFlZFCwt8crBZ0ZgFCNOrRrxwsz4e2/qoBTEGABfrZgMX224mMqq0CRi4c0IzEj1MXk2+HZg+jKC6+nXj260txPFtoOIVx4kG3Hrj1s" +
            "48bvbMOHDaJ1GwfT/oOH6eSJw1Ry4jhrDa1aZ1LbzE6k6xInEUFQACKrrSrAc4+kGKT1imuM6Ag+T1G8dshx1kef2qTF8UHtHnn+0GrtVfEcNA" +
            "s4FqFZrFm/iQWMqBSMvyb4bixGc2M0d33EwZFfIHLhxW5ZVWpwskOyQq3VQRSBLf92DV179WUcwWkMCN8SuLZ91y7WClgt13XD4/UEDV3pjZYK" +
            "dckIrLUAEN5FQ6d+Xp/Hq5lXiId/8g7V2szcaizY6bWaQZ8s+IqOVpwkOcNcmE75x8LC4Y0W76tt3YBZfahyQsrlky7mph0gilgEuCGffLGYev" +
            "fqwQ1DnJ5+tHPGzotqPny7aAMGoIQYwuXisRfQyPPN7jE1FbHge+B4QjESQoAASIofkRqLnASkTAPi+DBgc+T5w6pU30W0AmbDB3M+pdlzPjt9" +
            "3SySOyGEniA82oTDJsZz+B6Q37z+piOwMZ1j5wrJcd07dWzHpcWiHZkQZAgF4tqjA5HTT4LBqPVpKlof4LqCa0Kbs+4q2oV7o5VRlCKuqkskoN" +
            "YCQHgXVUPN9st+OwLAUkmWWSo1tkOHJbUWZaeIFBFNPbHoTi92s4WXqXrX6bMtKdIq2Jay2nXnhY24PppmoLBFjMfG8zAN9h88xAIgPtyHXRsd" +
            "YpBFKFRF7PQeBSq3JyZxpqZrJ3bzQQP70rHiE/x5Bw8d4QGoU66cYH6n1UgSxMd3tG7dikt9xbiq+PkD+D6o+YL8XJ9v+Q2qUtvxHEgO8qOxJo" +
            "QbsveQ4OSMLjSn3b4qYKjMAz//kTktWAwakWQqOnyEXn19JmdjQqOC1rR4yUr2BTRkJqCAWFusbTt8RiISAG4S0cy6RAJqLQCys7NF8+3MquzB" +
            "jPT0OieXnCvwfdiBEBvdWewjJYDdPjYPQBT8gJxsE0cjdKLkGPsKavxs9DrWojR6yES6cPB43tXwfVD1jx4t5iQb7ARCAIoGFlWRBlIbJKwKtS" +
            "nEcQoVVB5CC0EvOsT5MSlp/LjRHCotr6y0PfAQTOPGXmB7/qvKFWDyf3ia/EC8yu98DxY5uh2dP2yInaIrjr+xw2ENCcO6XhDQAhAEPbp3ZX8Q" +
            "5jyIMC6yNIVvprGODVyLv9amRiBlOrlaG9T6jq1fv16EAEeIEKDTMdEuMzPhKcC1dQpOv2EqDek2npRwR5IML0m6jyTdS5KWRr6yfhQoHU73Xv" +
            "04PXzHy3TRgJtI1s3Fa80Nqxq6Qh4pQIqWSdEIdk9EB0xbfPKV4+mqy8bZ6jDXqTv668UfZ02o7Y4pXoNsucw2bU5nFJZXcIUayLxy1boYoqMD" +
            "LgRDfHox5x9UVNKsjz7j3nrCqVlVFp8gA5x6KCC6ZOyFvOhxzs7vShXyA1UKZOs6YHwYNDpoB+Y10xpP47EybsE1cA7ck2JDgSNiuZrgKADCCw" +
            "889XiVZ9sUC0As3KxO7emXP/0xHTueS6fKi82bQmgHnUYZaW2YtK1apfMFW7l0J0Fgy2k1f7ZW0o60sg704fbV1ErpQdd97wpb4MDk6NXzdC06" +
            "gOo3qNtiZ3QikQvEWRTl9XpYCxADPOd9uoifZ41EkngCDuA0SQT5Udn4wUefxNj1VR03fBWtW7WiH92Vy76Kps7NbyxIcfdMCGo4bcW0oqZCdV" +
            "xDXQ44mp+fTwkVACIHgNpSW1lShoomIKYNrrFECjqaFjbFjYItiikq3ciMyccDnYQqy7FLx5XfVjc6TM2kSBhRFTPcx+Egq+oR70sPpsXsFvM/" +
            "/4rtfRENaAh/CD4TtrY5FNUMS/G56UbMJCLszphVjxZjTgjyv//hJ1zdKD7zjHO3Kh5Frj6aa4o8/eZu358rjCb8bk6ptprugnO79+0TBWHcHA" +
            "TczH85v00oFDpR21yAOonxyjByDAzlTDvcz/ZSY/sA6oOali8cPaLlt66edrI4m3eI59BQAzntdlTBMKjcytJrqDwIcXWvuvxSzj0QMxeh/osZ" +
            "eOK70QtfTKYROzzIj7yFOfO/qPZeQcCA/PDwY9e/ZOwF7Hxs6cTXrXsMTUtEYYDGvi7CNwHOnZGVahgKOFqXz6uVBpCfn88RB0/U01pTJA+kgP" +
            "PvIryW7GCHHHZPFVu5SSjkEYiyWjOLkOjqi26hIV0nUKQS2XwSh/jibzZUffTnQ9KM2O0bejGIMCv6EKBD8M7de1kdRLIPuuY6IdJFoR0gRAUh" +
            "8e4H87iNNSK48Zl9+Dfegww3fPYdt5qVbi7Ivk64Rp8v+Jo2bNpqJ1nB9wNTrDFRVUIXOCnJkgccRTaz4OzZPqtWR74hO5u/LyL7Bvp83lbOKU" +
            "BYZF07d+ZKpXCS5HVXB6/Pw2aA5EWs2gwb4r/oKAxcduH1NKD7MBox8BIKBjLOeH88aZye/cYSgGZ+gdfMI7BCe86iGwEMx0SPepiLqN2Hf+CL" +
            "RUvsAZZV7B5MfjQowWAQUeYKJPM9bWgYjhRp1F4g8QvXEGYSfCyTL7+UWrXKaNTjAdfAuQ1btoiNR9INXff7A60iYQlSe6/g7NlQJ9GFjKMqbc" +
            "YGmLySaMCGD/h8dOVl46lgzm5SFbPCC04dTPFpnZ5JIweaj0BVYbOqFkajnoMYaClJNOK8odyfEOqo8zjFsYLsEM7o1LNrzz7at/8g71bO5qMC" +
            "WMxoNAonJopc0OPQ+Z0tFYbVyQjkR3lw4XtzYwa3+LweumzCxU3iEK2Kc1Ykp+F6Anq8nipjXTV1fkkmoKrvysvGcQotOvticaOzLGa5CeKIxC" +
            "Gz6Wj1O6Bd/dbY52Dt3uefN5hWr93AO72YouME0pUxs85Zt1+Vx1+8F6OsJ18+Pqa8uCWT346CSBLb/YiYYFKxKMHG7o8sTiRGNUUORHWcq46j" +
            "5yQA7CxAXRsQ8HJnXlvKcDJEWlrS+wCE2ovEocsnXmSmBztqCpxlvaLa8Gxwet4bC4LE2IWgBSD1Fz354jMQeVyWVZgldn3nPeKwFu6pqvF4Mk" +
            "QwRLVgQ/XVb04wrGIvREvga/l29Xp7/UCTap2RTldfOaHJHIEiv0MAnGR/UDQ6gIi+qm02YN3Elq73F41AxIFA/UEmXmOnAdcHgiTCo4vQIH7E" +
            "37guv5aBTLTaWvjVUvu9jZ0CjeNH/j3CjrwrxamEzr4MTh+BOFYeoml5+2+/9Qbq1iXLzlpM9vvYkDAcZhRaf898fy4nWJk5EYrZGFZR6PzhQz" +
            "lluLE3PnHvwbmq0oHB0bp8Xp0EgERUpXqR7Lu/E06ix//vbHAKuT37DtCadWaLZnFTGus6iGPAbpQ9eACH+5AhFp9VGE96kTiFH8T1MUDz3jtz" +
            "YvIFWjr5xTVAFyAUecHRC8KLug9oSeMvHkXTpl7RaNGfqlDdWquOo4nJBEyR1ZGI09A10+4TNwJhQVED35gRAZQc3zRtChW+P9cenFmVEHD+Dp" +
            "UfOf3IaxfVfKmUylsfGA7hDvKjCzDKzAEh4EF+NFb5/s3XcqFVMl63unK0cQOYKQZnpxi07BK9+oGGlpWnF6WHrrpiPCkehTv1RhGbdnQqxgKF" +
            "0xMmAreU6tSBd30kEgm/QLIt4qaAJMhfWsbJUnPnL4gR8NACJowbQ7dMv5Y1ruo6KzU3uAIgQcCUHcTnGxN2IQ6yAy+7lM7LHkxr1m6kt9/5yB" +
            "rNRjR21AjOHESsGq/GI5qMusSPBXr/I8SH8l4kSwk/ibjGk8ZfRLk3fY/JL3xfqQBXANQT8VNsmzIXQixSFKlkXX4pe/SR9ousx04d2nNTzure" +
            "01IhnMGKLHM05+2ZH9KXS1bYxaxCQEIIQIDm3Hia/KmkMbkCoB6oqAxzPz6BZFoQIHZjtahqToj3hTC5NY327NlPH378OTdWEUJdhEjxb9R7TL" +
            "/+apv8qSY4XQFQjwWEtlxoxCGq5swpQMmRDZmKi/Rc4IzOOEOg6H34/uz5tGPXXs7y4/wHB/EBdFqCg1XMbkxF1G02YKpehVpCEAs1+CiuEQsK" +
            "XXDRLSYZCOiSP1bFF70J8e+Kykoe+iHmGR50VPUhsQphPpAf6b0YYILhrMj4a06ZkXXlaN3CgES+Kr+0GVyYRMIZ+8fiGn/JaN4lXCQHhBBGGi" +
            "/yI9Zv2MJTkpHZd+JUCe3dd4BfJ2EoKTooq6qdMo0RbddcfRm1ad0qKQR6dajumKrjaGJMAFneZjb9ML9dFKcUHTlCA/udHpPdEuAUtKLzjoum" +
            "hzMd+ru1G+nLr1cw4VEzEZsMZq5dLurxeTmjEj0eLp9wMbc8S9ZdX3AMnHNOqgYnOSwty6fns9cCtS0H5qvhkZWt5hACNJw6XYEm1OGWiviGoC" +
            "6aDkIr27BpG73x9vs8wAMQPhoeNW+NL+vQPpO6d+vCnZ6hxYldP9nrIUQTmBjHJpkDQsBRJ2cTqgGoUdXnU3zNshw40TjdDDM5F0lLhFMDRdMO" +
            "kB+7OQapoEpWOATZeWsYnAyFjEgkRzmJ3xxi/NVxDhyty+fU6UxlGT1ApGZbDpwoONuAcXcdVwgkLZAejXsksh5FazU8Hj1WzKW+bAqgliKJd/" +
            "3acM6q90h8KvBQq82wT49sCUeMElmSM6zmIBLUrQOHDnFz0OZy8c4VrVtnsLqIc4f96HQAtpRrkKwQJId6j4In56CTynCEpyBxc1Wvl0e6LVvx" +
            "HZsAcjPRYkUjXnDOUdyFSkApEomU+PXoFidnE9UT0AiFQqR61VOG6lFlhaWM/QVCoraUHQUXHbPuUQA0YdxoLgt10fRwrsHx48ZwG3PRKAXOvi" +
            "3bdtK/CmbxiC9UtEvYMR1t1psLnA1iHc9Juqar4KiTswn1AQT8AalMk7T4gwmHw3aH2lSE09mCHgCvvfke/44U20suurAJj8xFPMQaxM4vnHoC" +
            "yJCEQPhXwQd25SQ1s9QW1gBUlTkXzzdJkjRwtC6fVyvxh/7ieXl5cv79+Sd1Q9vgwSw+IhhVXGV2vLiYvZJms5DUhLjYUCNtsA+g8cZCuTh3oI" +
            "NvYw6xTSR48iUmOVdUMOe4CYzZIVgHJ8FNcBRcrc1MgLo3BJEkDASt8oOrmy6Taohpw1TL1mEukkOLO158kjv8YJwafADNFdVOciIJ7QDqtAfX" +
            "egVn222GpdW80yP/wApHlJWXs0TCUInmplLVFaI1FK4BO1xT+3SbPaxOuXzftm3fxc1STUehldHZDEJ+NqzJUOAaOMfzLMwRl2Y7MJJWx3I1sc" +
            "NB+UMNMorjbQ9c4NIyc1x2qkL4AThfXDPDSugcA/2rhZdIJCXMtu2mu0okBr05c7a9QYkMumgjTvZNBMx2ZWVnaAFWR+tiJ1drg1o7Ae1sQMmz" +
            "vqp04KPHj59OS0wxQeDsuIsCEYwFP3L0GKcAY+x4qp1vc4eziw+cfhjc+q+3P6BDRUf4eeyiaO7ZuVMHunBE9ul5C0muDQhugWtVpQGDm3XJAg" +
            "RqfcZDc3L4QyWZtquqGhXvFSHAk6dOcYplqgNjs0aeP5TKyiro+PET9G+ElUrLmvqwXFgQpbxYk2ja+srf36R/F87iWgBoAhAKSPoB+XOnX0vD" +
            "zxtid0NuDgDHwLW4UKAMToKbTq4mVAPIJzIQVZSofFc06i9XFLmNpmmYR4wZYaZUagHJQFgsKCldu2Gz/RxmxotBnC6a7r44W3Whlfdb78zmew" +
            "VwC23LhMOwU5D/4jEj7fc2h3UrOhODayywrCQgRVEkNaqWe5XwLidXa4O66jxS2BeulMgoYqcDmx1mY8oTJ07EOCZSFaK9tmL9IBNQU0/bY64/" +
            "oGlSssV9we6+4tu19ObMWUx+3B/u/mM5A5G09f2br2Py61Yzl+ZAfqfDHVwD59ifYTkAwUlw8ywDsOsvABBeyMnJkV964KUKQ6LvFI8HAUFW+n" +
            "EAJWVl5oFZscmWoGriBzamWxDUuIjv8IMfZPrB0Tdn3gJW+VEIBFsfTj4hJNq2bU233XI9XWSRX2qi8W71gpVzA46BayLnBhwEF8FJcBMcrUso" +
            "sE6ZgEOHDhWhwA0iFIgn8Du6qhYdPUq9evRoNipVooBzd9F4cK4tEB9tvZDmO2vOZ9zW26kNCKBe4+7bpnOXZEF+qRmtUVHmDI5FolEeDcYFTq" +
            "dDgBtiOdoAAkB4F2VDjokEiAM8dDh2Rn3qIjaU9N3aTdS/b28esuGi4YHx3PsPFnE4bOeuvTTzvbn2ZKT4OYgwAVAS/MM7cmnUBec16TSfRAAc" +
            "c5qZIgIATtY1AlB3DUB4F/XommhUQk6s13BKpyNHUroqUCyeQMBssy26ymCA5IUjh/GknVQNhTYWjh47zi3NYe+2b59Jfp/P7sRcXHyCIy4rV6" +
            "+j2XM+O+O9IjYuquRQEZh70zV8X1AZCDTX+yJZVYDgmF0FaBr8cjQajYCTdY0A1FkAPCFJuMJSUNu8s1QdssPr8w2ORsLchwj21tFjx6iktJTS" +
            "g0EzTkmpmQuAWXoYFLHgy2/sv6PM1MW54XjxCXrsyZeoorySV/bFo0fyOHdc9bnzF9LK1WtZ6EIDiL83gtgQAt27dabrr7mS+vXpxR7/5kr6eA" +
            "cguAWO2Rm3hq57fH45GonsyNA278SlsDjaYE1BCU6GUKgw8sBTj29UFGWwij6kcQfYtnVr0mAXN/MLXx1QZYYacqcA2L13P0/rbc455k0NCFFU" +
            "6QmCf/n1cvr2u/X235wxftHiC05Y4eQbMqgfXT7xEu7thy4/zcbBV8sUYLHBYo1ZCUAIAVJUoo3gZE5OjlJYWKg16FwA4WSQJGmRJEs3CkegU0" +
            "VpCQ1CoZoiDCiSn7BDYTbg0MEDmlVsOZmgWF57Z9POU6jdj4PoxARcNHoEDRs6iO38Xj27UZesjmcMR23u98GIM7F9Pp8p9MA9mbWfRfVxANZv" +
            "MEh+vk6hEHkk5ctoJKpJJCnOC71j9266ZPToZn/RawORjokf2KbFJ8wMLcDNB6g7OrbP5DFc8z/7knv2iYIrkB3NV9C4s327traAwE44YvgQat" +
            "8us8qJyM3Z2VdVAhC45TRFwT1wEFx0crNBBYDIMop6Tm6iyvRDHq+nm6qq0AIkqCl7DxygkyUlKe0HwCNSgmEGrN/ITVj5OVSaYbEqzbDLTDIA" +
            "hL5l+jV07Hgxfbt6vVXQY3C9Bab0XDHxEt7pq+2Jn6StvM8FwrwGp8AtYf8jA9Dj8UhqJHqIAmWb6poBKFDnlWolBCkvPvhiGUm0XDQHsTOVSk" +
            "vpyNGjKV8aDBsTE2SERxaLbvGSFbR9pymlXdS9ZBeAABU+AHFte/fqwbY9tID4GX8i5Nfcw3tns//BKXBLZNqKJiDgILgITta1FwBQr63KtjUk" +
            "eZFICOJ/IiNL02jbzp0xqkoqwbnAMtu2cYSeJC44QQGKcFal4vk3VK0+1hFGrr3273dp7frNMVN4W2ekU1rAb19r57w/ToNNReJbEIINnAK3bB" +
            "NTJABJcr3tf6B+uipsDSRZkDE3HA5HYIuIfABIqF379nFiRrNqtlAPILUUYSYz+cQ8dyxeNJ7gIZQtQAA4yVjX9zhTcdGi+62ZH9Lib1bGEFrk" +
            "8cen/qYy6Z0Ah8AlcIp3fzv+LyngHjjo5GRdUS+GinwAX2TDDi0a3QFbBDFJqCs+r5eKDh+2zYBUpIBY8F07d6Lp10+1i0qwWLdu30XLV645XY" +
            "GW4kLAScSazjUme83xHvhNFi1eTm/NnE2LFi+zq/nMZh1Rvq48e6EFkD0euGJC/QenwC07/u/xSOAeOFif+P85CQAcWF5enoLYI0nyPC+ytSRJ" +
            "dzYt3LJjhykAUrBXoHPBDxrQh/MCeMfXUBgk8+jpTVu2p0QIqi6o6VzjvfQg/jfLV9M/3phJf/7rG7zzi7Aq9+33eKhdZlvWspDFJ/wBLQmGrv" +
            "N1AJdimu5Kkm5yTp4HDoKL9b0ydQ8DxtcFyMqnmqb9X7tBiGUGbN62jcaNGZOyBBDkhjPwlunX0j//9Q6FIxFOUAH50YHmmqsvp/59e3IJaioJ" +
            "A3EumKpz4qQZ+oSnHj6Rmjz0eP3JkyVs68///EuOoAgzgD3+1mYBQYBw4KUXj6JWrTLsXgstRe0XwLmi8AdcEuq/BRlhQXCvPvn/CREABTk5Ot" +
            "8KpWRhuDLtkMfj6YxwIJsGXi8dOHiQDh89SlkdO5r+AEotOBciMgBRCAQBoGnmIt61Zx/94c//4L/9+oGfpFSIStjwf/rfN2jzVmigRH169aAb" +
            "r5tMHTu2g31qJ4HitKHGHzhURIXvzaWiw0ftJB/nZzkx7ZoreUw35i44BWcqXLs6qf8wp48cYS6BU2IKkMfjkcOVlYdkb8XCGC42pgBAyKGgoE" +
            "DJzc0t+eWTj8EMuEvVOD3LA4mOxgVbd+yg7l268HDGVHYIoujk5humUuF7c7hRKEdArGGU6D2H4pZAwE+pAEFIpOxCsAvyYszW//uf16rsjcBC" +
            "wNDt8B6SfKryG9xw7VU0YvhQFiao4mtppK9K/QeHyisrOa+GoyASaV6fzxNVo/NeePiFEnAQA0GosQUAUGg9SuQp1HX9rqrMgEvHjm0RN3H0Bc" +
            "Pp/Q/n8+/Cs22qt+ZulyomAPs6dN3shGSFpdCdBg47aEA1gafyOnZ+1LRjt+/SuSNlpKdzDr9bUm2CQ+qqWqX6b5biewqdHGwSASBUD9lbuihc" +
            "GSzyeDxZTjNg/8GDdLCoiLpmZbEtkwoEqAqi28y0713JoSw0CIH0xk6HFOFjx4opo2c3JkyqjFKHejr1qons60C+PnwfwvypCsLG79Y1iyaOG8" +
            "sDVpHCO6B/b7vk1/naVF0rtQHOn83ooiLm0Jnqf7hI9pYvOlf1HzgnvZyzAgsKFKgiJBmzTc8kaWIXrKispLUbNvAOkcoeXJH0NGnCRXT9tVex" +
            "QwxSGmQvOnyM3nrnQzp85Bj/OxUmKInzvWTshXTrzddS2zatOVTHYaq4Xn3i3yiUgor/H3ffSldPnkgTLx3LZdVO8jvzA1oyDKvPJrgDDtlVja" +
            "b6jz5gs8E5cK8+2X9OJMwwVwzpf605ebLThtm8fbvdLDTVbxoW81WXjWNvOHY79HCDarx6zQZ67c13WQiIjjXNGYKg2PUnXDqWm27gnGECODP4" +
            "nOjTqzvdNG0KN+fAdXEKiZRO5a0HRPNPcCculI7238w1ShDOWQAU5uZqhmFIaVFaHY1E1nu9PtkwkBdnqomHioq4ignkSGUtAIseKj7y1ceOHs" +
            "GpqyAEbiAWNdpUv/7We7YQqE8GXTL6AmDXTxo/lm6/9Xq6ZOwF3G9fPO987cYt22nl6vXsFBVEd5LeJX7sRgLOgDtc+8/P6zq4BY6Ba+AcuEfn" +
            "iIRoAPn5+UooFIKr/+/cEMORlYQbu2zVKntMUypD7O5XTLqErr5qEoex4MhBdSD+hnbVGE0NIZAKZcPO5ByYA/9xz600/YapnB4dP2lnz94DHC" +
            "UpePcjWvWdWennFITN+TokGuAKOBMjFJH8w9yS/w6ugXOJ+K6E6FuQRrBFfvPkb7pEZN8WiSjdKvIw5wkaBv2fO++kLinuDARESjB2ullzPqW5" +
            "nyw0e9xZZAAx0JP+1puvY6KkQn6AWbar2116vlm2igUd8vsFnKYPMvx+kDuNIyci3Cc+p7lfi0Q4/+A4/5/XXnNuElz4YxCV+fTIwKcfffqg4F" +
            "xSaACiRNg6sNn+QEByOgPhFYdE4/7lKS7p2RSwwmQIcX1v8iQK+P38HNJcIQiWLFtFb7/zIWfGpYImIFp0iZoI9N2/8/s3ca1E69at+DXCLMB1" +
            "Qe+/N95+n+bMX8Bz+0T4sLZ1BakKA+vD42GugDNO5x84BW6BY/Ut/a0KicvOycnhB49Mr6gqx4NsZyBsmk3bttGJkyfNiAClNkROO6Q5QoPXTr" +
            "2cF74IhcHJ8/XSb7kAxmkONHeIttw4z9EXDqfQI/fTPbdN50QpAOeOZCCc76lTpSwEn/v9/3A7NaRPw2EqkCrXpLYAJ3jC1smTzBX2mcU4/zQd" +
            "3HJyLakEABwSeXl58nO/Di2IhCu/9fn88PJo4sSKT5yg5atWmTHNZu4Frw2Eyu/1elgAXH/NVafNACsfAEIAI6uFJpAqu544FzhEoQ3cd+/3uW" +
            "YCWoIQEKIPAHrcQRCEnvkDD/bAdB/4C1rasBUDWqPXyxwBV+yN0jA0cAmcArfAsUQ4/xKSCBSP7OxsFtuyJP9RUZS/Q7GTHCf37Zo1dPHo0ewZ" +
            "xw6Z6jJeEAHS/JqrL+N/wwkmeryBDEuXr+ad75opl3FTS2THpUIsPKZWYuggevShn9G2HXvo3Q8+5sYpzso/gXc++NgWEBi4itbrPbp1sbWn+M" +
            "9NFRhW6K+0vJw54twkrb9J4JSTY4lCYq+mYbBhkp+f7y31Gau9Hu/gqBo1JFQCIDGoooJuvu46Gj1ypF3e2BIgCA1bF7PrhBAQf8POCKGI6UJ3" +
            "3z6dunbJYnUZRTOptOBFReCOnXvo408XcSGRaPAJiDRhAB5vXJcLRwyjyVeM52agyIdHqnB1mlJzvVa6rrPgx+4/c/ZsShNjv8jQvR6vFFWjmz" +
            "Ii0oj8/Pyo1ZLbSEoNAAeWn5fnQZjigace/5vX7/9dVI1CXZE57KMotHj5cjpv6NAWQ37nwmRNYMplLNcL3p1jl8Iiiw4/GDn+v/94m7Pr+vbu" +
            "QYrX2yzn2FUHnAMiH6jv79unJ8/zgxmEsKAASA8PMhJeoBnh7zALcJ1gRky/fgoLyGBawO6PL9Bcr5VsOcrBDXDEcU661+9H4c/fOMwOvoZCpw" +
            "ceJgAJv1JWeIIeeCGvoxTBEFGpnVU0AjWAysvLKWfaNBpzwQWc7dSSBIGtCYQj9OHHn9O7s+aZzS+8HkIhpdgBBUluu+UGzqBjmxkCtBkubieq" +
            "UuNRHgxBgFDpth27eRiIAHdUcoz8EtcmLRBgs+CG6ybTwH69yevzkiIrdhhSmFcCyXzNdF1nzWbZt99S4axZFLSq/hD6M1PHjeOGzxj64oOhI9" +
            "b6SaijqEGujFUmrD3w28fygxkZeeVlZZokSQhdcGJMh3bt6L477jhDgrckIYBZd3PnL2C717lzORc7quMgBAYO6BPjQBSNMJsrqrPnjxefpBXf" +
            "ruGN4cjRYlr01dIYswAEFwNBAGgEyCmAAMVnXjjyPBo39gLKsBqIOBOMklUzkKzR5q+8/jodPX7cTP01j1sLpqcr5aWloRcf+22+4FTCv58aAN" +
            "AC8PjrZ55ppxqRzfFaAKa6TrnsMpo8aVKL0wLiNQH0wUMfwVVrNvBoa+xsZjzd9JTDMditSxY7xIYM6n96l7N8BALJuLjPhvg+gc7nS0pKaenK" +
            "76io6Cj7i3B9Tpw4xX8XBUTx5cdozda/Xy+ezoS0ZIwEF2srGesNdGv3n79gAc374gsuiY7f/T2Sb9Azv/71cbw+0bs/fyY1EM7QAsrLVIkkj2" +
            "QtXjg9fvbDH7I6l2oDROqSMQiA+F98+Q1PvEX5MIAFgHUqdjwIggH9erNTDANJnDMI47WoZFngtYWzarAqgmIuIAQApgLv2rWXDh0+GvN3XAse" +
            "GhqN2lGXC0Zkczuxtm1a0fhLxti5CMniKzAsEwfVfn/8299YyAmTxyBDDQbTPQ29+wMNdgWcWoBG0XWSLGVpmmpHBHDCl44ZQ9OuvrpFRQScEP" +
            "FwkB1C8LMvFtOyld/RwUOHWR0WixvrVHTT6dK5E40aeR4NHtSPsgcPOKOBRlUmVXMSCE5hADiJCkfZqu82sJ+Ak6pUjXsSIqwoUFV4EbkIfXv1" +
            "oIvHjuT+jM7vkpro2gjP/6yPP6avli3j34XnX1E8kqEbRQp5hzXk7s+fSw0IIbl++WTe3cFg2t8rysvZF+C8AT+5+27qhL6BKV4jUBOcOxK0ga" +
            "UrVtNnC5ewyosGmmJhw0MssuVQg4/JRJmZrVn1RW09FlEqId7DL0rKzZbhKkcKQP73Zs/npiTRSJT2HyyyiQ3fgGgrLgaJDh0ygM4fNoSdiU0l" +
            "CEzHr5cOHzlCf/7HP+LNHy0tGFTKyyvu+f2joX805O4PNOxZG4aUl58vHW933Osrbfed1+sdGI2EDfYEwBEWDtOQAQPozltuoXA43GIFQLw2AK" +
            "C3IObjvTfrYyorr7BNg6p2OVw3ZBv27N6VMtKD1L9fb35MNYhoiJhGDXBSla5zj0IUH3308eecVozrJbSmeHPqghHDaOyoETR4YF9bEDSmEGAz" +
            "xe+n195+mzZu3Uppfr91P3Xd6/NL0Wh0SyTj+PntjreLhvLzcWAN5ilv8DNG1xKkLv7qt3mTvQHfvGgkgrvAqxwXHGrd92+8kUYMG9ZiTQEn4p" +
            "1V2Nk2bNzK6bIQClgoWOyAs6W2M3pwxaRxNHL4UG5EitegKActy1IFNSUCwdm8/0ARzftsES1d8R2pUdV2ForoiShNP2/oILrjBzdytmFjCQCh" +
            "+q9et47efO89LhRznA86/ijRysiU3z0Wmi+405DH0ygiD9VLhYWF2gNPPj7PHwhMDldWng4LRqPUvl07+vFdd3H+c0tIEa4tnDv8qVMlVFKK8N" +
            "gxenf2PNqxcy//zdlnIb6STqQiT508ia6/5kreIfGS2kZeQRj05BcjuZMdzvPGddm3/xB9uWQ5ffzJIj5pEVLk6kWYU6pKQwf3p7t+MJ2nPTe0" +
            "EODBOah/UFX6yz//SccQ9jvd7w8Vf0q4snL+i48+MUVwhhoYjXJX8wxDDkmS8eATjw6UfP41hq4pKHE2R5+ZLcTRPfj6FuwQrC1EiGzHrr2cTv" +
            "vd2o0xf3cKAdGFF+ounl7+7VpuTlJT8874+v2O7TPpR3ffQtlDBjbLGgWo/Xv27WdzCjkXTsGoWNcHbcruvSOHhYAzOtNQu/8HcPwtXXq61Tdm" +
            "fUqSLsmKZkTCw194/MkteYYhheo57qsuaLS7aYcFn3z8qWBGxm/KS0o0SZZtUwCzA+79wQ+of58+7BtwxrhdnAksYHjADxUd4ZwB+FDWbthCH3" +
            "/CsyJigF77WNTfrl5Xr6pD2Mk/uusWHnLSHIUAAE0TQhNpxWjfDieibA1wFU1L770zh3r16NYg54jvga2PKb+v/vvf5HO0yDN0XQu2aoWkn6df" +
            "fPSJRxra8edEo91JhAXz8/MlakcZ5WXSt7Ki9FVFoZBVKNOjWzf60e23W+GQRjy4FAF8A0ir5eac6Mpo6fvInUfzjYVfLa3T5zn7+LMQuPsWtp" +
            "ubU2VePJnhGMR1eLNwFmdjik7NeB0E5a/+60cJz7QUaxmf+9c33qC9+/dzrgILHzJ0j8cr6Zq2I5huXEDHqTQ/Px8aQaOkyCa2GOjsLcRRy3zq" +
            "l0899hOv4puvRaOcAaRbXtGde/ZwRtR1U6ZwzUAqTxM6V1RFwmAwjRdxVZg6eSLvcoZhZhlWC4l4ft/iJSs44QapqajZR+OSv/2zgH54Z66tCT" +
            "QHbcBpEuF3ZFqifTv+XfDeHE4yAhkhNFGXUFkZ5uuYSKC0Ny0YpNnz5vEad6j+JBmErD85qkZ+Evq/vz1ltfputIYZjX73TucGPF4QDAZznLkB" +
            "omT2nltvpUH9+7v+gFqgNok/dSUqdsnVazdw2TI86s6wI7SJB/7rR9Qlq2OV35XsEDY+HIDzPl3E9RgnTpbwuSHbEnMc4fhM1HkJux8Tfv7+1l" +
            "sx3bFPx/zLC3//6BO5jan6CzT6Frt+/XqkOkuSX/rPSDhyWPF6IQRP9z6SZfpw/nwqKStL+YEiiYCzrbZzt4vvt1/b68iNKX1eGnPh+XTzDd/j" +
            "EJmY9Il7c+BgEW2x6vibYxcj0bMRms3lEy6mPr172CYAzKZE+p7EgA+sZaxpp3ORM/68XgkcABfACXCDGhmNLgBCoZBeWFgov/hg6LAWjfzc5/" +
            "XiGExXqNVH79CRI5wiiZvk4twEgjNhpqphHPE/AEJo+H3sqPO5tx/+jbCZSFT6fNESeyqwuG/NFZKlBPO1kk2nYCKBNYy1jDUtRnxZ0LH2wQFw" +
            "AZwAN6iR0SRGNtQcqDsvPv5kQXl52d/T0oIeQzc0Z4UUEiUQKhE50i4aRjhU9eOc4oTwH/IAoDKL+7N12y56s3A2p+EmkwlQ04wB599g0iA8uO" +
            "CrpRwZ4CIca5Kzc5ZBIlR/rGGsZafdj7WONY+1Dw40heov0GRetpycHB0NDiV/65+Hw+EdXr9PQSqk7TQJBNghuH33bv490ZLZRe0waEAfHv2F" +
            "2gOhRcBEgAaAQSdAspgCNZlCzr8x+b/8ht6bNY9blKPGAgk5Xbt0SsgYdw75BQK8drGG8bvd4w/pvn6fgjWPtQ8OgAvURGgyAcBhjvx8evHBB8" +
            "tULXwbHCKyjPwgcymJ5hjvfvih6Q+IbZXkouHvDz/Cbh1/yWi69urL7euPGDp2yo2bt9GOXXv4uep23mQSCCIfYOFX39C/C2dxajWEGZ5DuTBm" +
            "F57rDEu2+xWF1yzWrij0MuwBH7zGNax5rH1woLFCflWhSeNsyHTKy8vzvPTo099EopFfBdLS0BCOVSFzp/HR4aNHaeasWSk/XDRZIcgzZHC/mC" +
            "k+wNr1m+mtwg855dY5JqwxIb4TzsmNm7dzog+KgRDSE3+Dar99x25as24TzZm/kF5/830O98lwCKrcqIbHlvfqabZfO1dgrWLNYu06E36wtrHG" +
            "sdax5rH2GyPbryYkhQHHFyIUUh94Km9mWlra9Ao0D5Fk9gCKVOGJF19M10+dSiWlpW6qcCNCqM/YyT5fuIRe+/e77A/gfHqPh3fPqy6/lFNpmy" +
            "JBiPsCaDo99uTvadfufWZvBU3jAqibb/weNwRBGjB6MArEpwIPRBbgHTkcBjyXVGC8t1VGBn0wdy4tXLIk1u43dDUtmO6pqKh458VHQjeLNU9N" +
            "jKQQACJLMBwItNEpslJRlD7hSFiXrUwgkR9ww9SpNPbCC7m9uFsv0DRCABmF77z/MVdxih59Qwb1o3tuv5l6dO96xlDQxjg2qPJPPv//eKCI0x" +
            "8hOgzzWDaHI9lZDDRkUD8uBkoE+dHOe+nKlfT+3Lkx8X7d0HW/zy9rmrZTJt+F/srKk42Z7VcTkiLVTlyIZ3/96+KIpufqhlHu8XDIRGRMcAjl" +
            "vTlzaMu2bXbvNBeNdn/4EeQYdcFw+zlkFILsW7btojfe/oA7GXF+fSPfG+6jqOk2sQUgnEByEb6MaSiiqhzhuOs2k/x47lzIjzWJtYk1irUqSi" +
            "6xhrGWsaaxtrHG8XwykD9pNAABoRb98olH7w4Eg3+PRCIqGYbHWeKJlOE7c3Ope9euXADjagKNByGPP5z7Ob397kf2jikIj0acP/2P2/n3xuq5" +
            "J7QTNFd94633uRGI0Eziy6NFV6Dhw4ZQejCNq/86WxmN9U1rxrljTe47cIBeKyjgNQlBc9rul1Sfz+epLC+/5/ePP/mPZFH9k1IAAPfdd5/3lV" +
            "deif7yt4+/lNEq4/7y0lL0CmPvExcNRaPUKj2dfnrvvfyIf7uVg40LONU+/nQhzzVA2jB2YDyCTA/8/EfsUAPqQqjqOgTX9n3wA6BXIBqnnDxV" +
            "wgk42OUhoNBe/cKRw7hL8HnZg8/ob2DUl/yoYfF62eP/p1df5Uf82w5ZG0Y0mJHhLS0pffn3jz3xC7G2KYmQFCaAE6+88ooKKYkLVl5W9s+09H" +
            "SvbuiqfcF9PnYE/mvmTO6o6rOaiLigRmxn5aOrr5xI10y5nPMD4EnHrosehh989Ik9Jrwun+lEXd4riIvvn3DpGLpl+jXULrMNk1/sxJXhCE0Y" +
            "N4Z7KCLcF58nINWT/Fh7WINYi1iTosLP/LuuYu1iDWMtY01jbVOSIek0gJjSYaJAeUBa4PP5R1eiaMjqHyC6Cvfq3p3uuuUWbqsUgbRPoqy0VI" +
            "Zw9EHdfu73f6HtO/fYFXUQCI/N+Dl74c+lWrCuEQURbwcBP1/wNc2e+xkdP36CjxUC65n8B1lDcR6TVM9jE+SHI/Sfb79Nu/fti8lYRX1/IBhU" +
            "IpHw8mClMQkNjZPF6Zf0GgAgLlQoFCpXqHJKJBpZ609LU3Bh7XThtDS+8LgBuBGuJtB44PCZpnHVHMqP8Sj8ARACsz/6lFuY1ZZgaIGOWYlIzk" +
            "EF4t59pjcfqG1cXvgisAlMGj+WRp6fbfcyQJaf+F3U+ieS/Olx5MdaxZrF2sUaxvPJSP6kFQAACiOQI/3sr58tViPR23RdK/b4fApCKvg7bqgr" +
            "BJoOItx2xaRLqEf3LqxyQw3HjD/k2L8zax4/Vx2Bnc+D8O/NnseDUdDiGxEFxPSdFYe1EQTOWgYxPcj6soTMVdSrIb8QLlibvEZ1jdcs1i7WcF" +
            "MU+TR7AeAsGnrp8SfXRisiUySiYp/XJ59VCLghwgaHIGZm2zY8sgy7rEgRxi47/7Mvad8+s1jobOQV9wsCBA5FZOz9u2AW7dy9LyaPv6bPcar2" +
            "yFBct3HLacLze8/tfHVdPyv5sTaxRrFWsWabssgnJQQAgAsIB8qLeb9djnbJVAshwM4YVwg0KJwqOjIBx18yijMDUVIrCoYWf7OSNYKzkRcjvN" +
            "LTgxy6QzQBHnyMSn/9zffoy69XcH6B+M7qKv3E35EK/NY7H9LOXXvtnAC0Bsdx1Rc6/Ag+31nJj7WJNYq1ijWb7ORvFgIAQNy0LkKAwzEYtuAK" +
            "gQaFyP/HZKLp10+lUSOHMYnxPIj80bwvaPbcz7n3Xrz67SQzRqCj2Ei8Bi3I8DsqDv/81zfov//yTy5Brgl4PYqT/vHGTDYfOBfAapmOFl/BQK" +
            "Be56hbcX6sqbqQP5li/c1eANRWCMATi4QMxGTx6GYMNjwEkRF6G9C/j/Xc6b+btv2nLASAqnZwCI3Kykpnqyz+4Qw+WWZT4K+vvc0CIV4LEKo/" +
            "yP+31wq4R4HppDS7/LRu3Yru+sFN9RqMolsZfs41FUwh8gPNLm5mFw6FHhuNSUNElBmJRuy6AeGJxo3KnTaNBvbv79YONDBEBAB5AG/OnM1Zec" +
            "6Owvj96qsm0sRLx1DXrp3tdtw8JEPTuC9f4Xtz7NFdguTxyTrdu3amW26+lgb2683EBtAaHZ2Q0aAELdKd/gKEJG+9+To2T8Tn1jW3f8u2bVQw" +
            "axaHnZ2mZSqQv1kKgKqEgEGUqUYip/MErIUFL/SN3/sejRszhkrLzNl6ydTBJpUgCIsGGwjpofW2s5kocjV8fh+n4k6//mrOyoOgxhyD92bNt8" +
            "d3CfJiCjLi+HheZPUB8BV0aJdJMx74Me/yz7z4Jyo+cSpmXBpy8TEqHA0+nnjkF3Xq8mtY2gV2/sXLlnFuP76fW6I5+vjD2y81c/I3KxOgJnMA" +
            "N8KfFjidJ4BSTysUhMoslGeiLlv0gHfRcGiX2ZZyb/oeTbx0LGsAIvwGBxpyA75YuITemjmb1XmE/WZ99BmT3C44kiRO273/p/fQj3/4AxYUov" +
            "wYkQa08T5y7DgnIWFC0tGjxUx+kFT0kMTnIdf/hmsnM/lre891q2gIawVrRlT1KXHkx1pLBfIDzbbrphACobzQ8l8+8egVvkDgb4Fg2sjKigru" +
            "JcA7EhHnZqM2G80Zbp42jesHkL7pFhElFk7bXAgBEAr5+eJag9wgM57bvHUnmwxiFBwPzrBKdMdcOIILdfCTlhZgFX/JslV2NACRBeHhF5qD0B" +
            "A6tG9H4y66kFuZIe+/ttmIutWGDs4+NPPA1F7hODztm9DVQDDNo2n6qkg4/MPf5z25qjmTH2j2+rCItf5kxozMVm2D8/x+/+iKsjK7gMiZOtyp" +
            "Qweafs011LdPHx48ArgmQWLhDMkhw+/fBR9wONB5rZ1OPOzquqbZ/oLhwwbTffd8n52K4vVoOoJuP9AaQFRoBZdPuoQ/59MvFrNWIEnI8CPq17" +
            "cXZQ8ZYCcCnU0AGNaxBINB2rFzJ73z0Ue8WZzRjNYwosjtD4fDy0tOlE/587Nmkk9zCPWltAAAxBjlBx98sJXSsfXLPp//3vKyMg0t2CTr7puh" +
            "qQg/TrnsMh5Gil0Dk1pdbSDxEMQ7dvwEvfbmu7R23SZTlSdTC4jH4IH9qHu3zjTlign8KD6jvnX6ojagJvLrus65CzAd0L0XDTw54cfh7DOHWE" +
            "h6MD0duf2vakdO3f/CCy+UNMbo7sZASggAAN1VRcrlg0/lv+Txee/XVBU56zGTh7CgYAKMGDaMpk2Zwi2c3InEDRsd2L13P4We+QOr7gAIN6B/" +
            "b9M5ZxBlZKTT1VdO4MYcQFURABE1iP97Va+tTa6/aNtdUlpKs+bN49bdMAGcpgyadyoAxqNFoi+/8Ej+L+LXWnNHyggAAMI6t7AQ8we1B5/Mu9" +
            "fj975MBrWKRMJ2j0Fnn8HOHTvStZMn06ABAzgO3ZCjoVsquB2XptGrr8+0bXjs9pdPvJjatGnF11s4786241fVMyA+r6A2xMfnBwIB2rx1K0/s" +
            "wdAOZ/8+83N11efze0iiEjUcvf+FR0OvYtcvyMnRk7Wwh1q6ABDI+yLPE7ospP7iyd+M8fuCb3g8ngEVFeWqRKwJxJgE2FkQJoRZgIUI7aCxut" +
            "m0FAiSoi4fuzjKc53P4x7gajfkdRfCBbs8zwX84gsO8+F4nCq/WTpkDu5QVXVrOFJ++0uPPr1MrClKMaTsKhfe2Z/NmNE+IzP9T16fN7eyvAKL" +
            "ABLcbjYKwATo3bMnTZ44kQb068dtnVDu6moDiYOwyatzzDWkwBXhPaT0bt2+neYvXEi79uxhE0Acj/XIayMQTKNoJFpQWlz20z8+++yx5u7pb5" +
            "ECAMgpyFEKcwvZUfPQs6H7JUl+QZIkTxRJQ5ZfwM4eDJupqheNGkVXTpjAKiG0AcDVBhKDxm4bLr4Puz5Mvk8XLaJvVqzg5+JrRQzD0Lw+TKcy" +
            "VMPQH3x+Rt7L8WsoFZHSAiDeL/Crpx4bp3h8r3q9noEV5RW4qXaUwKkNwDdwxYQJNDw7mxcJTAXXLGg+EOo+VHsI9zXr19NnixaxrV/Frm9ASU" +
            "gLpinRqLpFUyP3/u6R3y5ORXu/RQoAAaHG3ffww23aZWb8zuPz/gjE1jQVvoEYByE/r+s0ZMAAmjxpEnXt3JlTS92QYfJDhPaQDnzg0CGav2AB" +
            "J/UgLTnO1ieDDBUufjyvRqJ/PV5c+qtXnnvuZCqr/C1WAAA5OTlKYaEwCZ64VSLpRa/P07WivBwGKmLUtm8AF6YCDUa8Xho9YgRNHDeO2rZuzS" +
            "mtrn8g+SDsfNQcnDh1ihYuXkzLV69mwZ3m94vZfPxagwyUClJaMChHI+oBg4wHnp/x+Fvxa6QloEUJAIZhSHmUL4WkkP6zvAe7ZgQyXlS83ltB" +
            "ajUaQbgwJlKAhYUQYds2bWj0yJF08ahR1KpVK64wdMOGTQ9xD1C5V1JSQktWrKDlq1bRiZMnOdTnnFtg+fk0j9fn4RFi0ehbpZWlD/wx9MKBPC" +
            "NPDlE+vJMprfLHo+UJAAtONe+hZ0NTiaSX/X7/wIrycnYIxTsJof5j9++alUXjL7qIzhs6lBeYiBi4PoLGt/GFZx8Ceu2GDfTlN9/QgaIi1gJg" +
            "BsQ7+XBP04JB3LMtRMb9z8/Imxu/FloaWqwAsB2EubkyVL6Hn324jSSn/0rX6SGPx+MLhyt59cSYBZJk+gKiUerWpQtdMno0DRk0iEtH4TeAkH" +
            "AFQYPeL3P8Nmx8n49LvDdu3kxfL19O+w8eJI/Xyyabs4koq/vs9Q/IqqpGZJmeN/Sy3z0347mTUPcLCgpS3tFXE1q0ABBw5nU/8FTeMI+sPC97" +
            "lKmGoSMefEa0QAwrxc7fPjOTRg4fTmNGjqTMNm1YCEBInMusORdV5xCA3CB/8cmTtGzVKlq1Zg0dKy62S79jiG95970+r4K0D13V5qq69tCLj4" +
            "TWxd/zlgxXADiuRUFBgSyquyyz4HmfzzsM/e0QLSCDlHhBgEo1ED6zbVsa3L8/C4IuWVlc2hqBeVCLohQXNaj58N4jZq9pdLCoiIm/ads2Kj5x" +
            "ggUCqgnPIL5Emund55Fl64iMh4S6b1XwQSsw3OvuCoAzgEIPPKLYIycvz9c7oNwuSfSE3+/vFq6sJE3XqhQE2PmhFcD+7NurFzsM8Ziens5CAj" +
            "+1LVRpqXCO6gKxzQYgZbRj92527OFRdH2GJlAl8WXF4zd9M/sNgx7fVam9URgKRZz3tanPM5ngrsRq4AwHPZCX18kT9PzUMIwf+/y+rEgldnYN" +
            "TiM53kcgEoe4rVVWFg3s148dhvhdtLZyhUENpLeuEXZ7OPa2bN/Ov7MJYCX2VGHj6yC+L+CnSDhSJEnSX9Ry9U8vhkKHW2Jory5wBUAdzIL/eu" +
            "rXWWly4CeGJP3Y7/dnRSMRkFmDp1AIAmceAUwDkB0hKjgNB/XvTwP69qWsDh3MQRpxwkC8N5Xh7PwbQ/polIqOHqWtO3bQ5m3b2KmHUKtXOPbi" +
            "Kv/MWD4ZXq9X8WIuYThcJBnGXyr0yj//4ZFnivAaV90/O1J7tSV2WKkiQkW/fuqpLE1R7zAMusvv9w1Dc8pIOMxOJ6vQSDpDK4jCj6BxXrpTGK" +
            "BLERY4XgOBgNekkkCIJzwcdiA8Z1xGo9x9J4b0lZVmXz6v94zd3tL0sePLPr9fUhTUcETWSRL9U9E8rz/zyCNFIqyXn5+PsJ9r558FzXt1NbEg" +
            "yMvL85UHlNtlmX4okXSJx+uhcGWYR0M7zYPqhAHy0lF30KtHD+rfpw917NCB2rRubbfUVh0CwfkZyQwnYQXhYa+Lczp56hQdOXqUtu3cSbv37u" +
            "X8fNRf1EB6W82XJdnjD/h50o9Bxte6Tn8LVmpvhEIhbgzoEr/uSO7V1EwEAfDQs6GrJJKgFVzv8/tag7zRSIS1AmcYsTphgCaXGRkZ1KNrV3Ye" +
            "ZnXsSB3at6fWGRmEjjQAXid+bIJY5sYZvzfUuZsX4IzfBdnFDx+vqtKp0lI6euwYFR05wk68vQcOUGlpKbdtr5H0VhgP187r80kQIpFw5JQk0Q" +
            "cGGa8/PyPvE/Fal/j1hysAEuAjyHFUjT30bF53IvlWMugOWZaHczsps5BIJ8kSBlVoBljvILbwCeB9ID+EAIRB506d2Fxo17YtN7CEwMAsFAgR" +
            "vB4CBxD/rk+3HIHq3odHkdvAcwCtf2M4EwiNRqvHT5xgtf7Q4cNMepAfQgDCQNj8IH5VU3/FTk8GyR6PR0ZiD96n6/oakuh1Iv2t52eE9lnHKB" +
            "UWFsI/44b0zgGuAEgQ4GmmnBwSySX4d58Lh481DP1umaSpilfpDrJEI1FSNdVc6KYw4GY44mYw2RwCgc0A5BIQsRccWgISjjq0a8fmAh6Ridgu" +
            "M5PJCLMC5MTOLHZi/gp8nvU5NQF0hLou3gPgOPBvHAvUdQiZ48XFnIl39PhxVuvxiAQd7O4cBbE+h9V/i/Dcawc/jq/DM+JaeBSP7PWZ/hAtqu" +
            "3TyZgrSfI/dq5cs1R48ZHAQ4WF5Hr1EwNXADSCeZCXl9e6PKhMkolu0HXjKq/Xy8LA0gy4LJUQxa4imuB8ZGLgB7siqINCGKjcssz5BgA0BMTJ" +
            "8R6UMXPRCxpgBgKU1amTmVVX3bFbdQ9Fhw9TOZxxPGNP47JaEBd5DtjhAcTnRb8/aCJorQWtRYwHt65FzKPTe08SGSjDhoDwCCdoNLpPlqVPdK" +
            "L3g+XaglAodMpxDV3HXgPAFQANByknJwfmAY84F08++NxzrQy98nJFliZpmo6pRgPNqUYGCwRNVQ1DIs0hEGwNoSqhYDh3aetRTLGxi2EcHnj8" +
            "pSYBgL/ZPgYxrccx2ENoFeIx/jjizAdzhxeEh1Li8UggPMZ1hysqNYNoi6LI8zTdWCDJgc9fePjhEvFmhPEKzd3eVfMbCK4AaAwYJOUUFsg5RD" +
            "HCAAt8zf4dAyPh8BTDoPFk0ChZlnoiro1ol6aaJgAZhmZIFo0gEQyzeUGVN9JyBBpV2PxVTeatClW9T6rKARh7joYhxZAdR6qwCeCBCQDzJ0K6" +
            "buwhiVZIEn3p8/vnDe/Wd0v8NSkkosKcXKgqbhivgeEKgCYSBkPXr5fiS1Dz8vKC4Qw5W9donKEbE9BBm4gG+vw+xaxrh19AJV3TsbuDcjoLBt" +
            "xICAWTh7KVhJDI+2tt5FwdyWoFk52/l4kuy7IsyYqMLZ5k2YpwhCMg9hYi2iTJ0iJZocX+Un19KBQqjztvz4bsbMMlfePDFQBNCykvL4/H4m3Y" +
            "sMGId2yxhrBjx0BdNgZHtcj5hqadJynKECKjs0RSJhxmGIjMgzMsdV9Vo7w9m8M0Yvtf1XpHtTQN8U+MXjedk/D+mxPXeJ4fhzI1dmwaZBQTSY" +
            "cMTdsoKcpar+L7TtalTcP7xu7wwkE6dOhQfL4eCoU4ye9cL6SL+sEVAEnoNwA5qhIIQihsP3q09fHjRf0kj9KTiM7TNLWtJMnnk27IBhnDzGxE" +
            "w+/z+4NC6wdhTVv+7F4ACBMhUMD7SDhcTiSFuW02SetIlnTD0L9TFA88gmsNVdvTrl3W9n4dOpyqalaeILx1Tq49n0RwBUAz0BCys7Ol9evXSx" +
            "uyNxhna1H98LPPtpGME3JEVTL8vmD/SCQC/RxTrXt7fN5eWjTKw+6q/DLDMBSvV1Ij0d2yrOzSdV3y+XxGOFK+zefRSg2prf7cjBkna/p+tNEe" +
            "un4ojtlYv3694e7wyQ1XADQ/gKdwJnKEAYLBel5vjHJXUVYLpQL/AdHhqbc66+ApV51vRnAFQKoBvngiys/PlzZkZ9v3F07HunwMnHKO9xr5+f" +
            "mG5Vx0Ce7ChQsXLly4cOHChQsXLly4cOHChQsXLly4cOHChQsXLly4cOHChQsXlET4/wEHqYeqZoQCcgAAAABJRU5ErkJggg==",
    };
    static readonly Bitmap[] Cache = new Bitmap[Sizes.Length];
    static readonly MemoryStream[] Streams = new MemoryStream[Sizes.Length];
    static readonly object Sync = new object();

    static Bitmap Source(int idx)
    {
        lock (Sync)
        {
            if (Cache[idx] == null)
            {
                MemoryStream ms = new MemoryStream(Convert.FromBase64String(Data[idx]));
                Streams[idx] = ms;
                Cache[idx] = new Bitmap(ms);
            }
            return Cache[idx];
        }
    }

    // 返回指定尺寸的新位图（按需选择最接近的内嵌母版高质量缩放），调用方负责释放
    public static Bitmap Render(int size)
    {
        if (size < 1) size = 1;
        int idx = Sizes.Length - 1;
        for (int i = 0; i < Sizes.Length; i++)
        {
            if (Sizes[i] >= size) { idx = i; break; }
        }
        Bitmap src = Source(idx);
        if (Sizes[idx] == size)
        {
            return new Bitmap(src);
        }
        Bitmap b = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(b))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.Clear(Color.Transparent);
            g.DrawImage(src, new Rectangle(0, 0, size, size));
        }
        return b;
    }
}

namespace DesktopGrids
{
    // 全应用唯一版本号来源：发版只改这里，关于页、安装器、使用协议自动同步
    public static class BuildVersion
    {
        public const string AppVersion = "1.0.2 Beta";
        public const string AppBuild = "20261224";

        public static string AgreementDate
        {
            get
            {
                string b = (AppBuild ?? "").Trim();
                if (b.Length == 8) return b.Substring(0, 4) + "-" + b.Substring(4, 2) + "-" + b.Substring(6, 2);
                return b;
            }
        }

        public static string AgreementHeader
        {
            get { return "版本 " + AppVersion + " ｜ 生效日期：" + AgreementDate; }
        }

        // 将协议第二行统一为当前版本与构建日期，正文其余内容保持原样
        public static string NormalizeAgreement(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            string nl = text.IndexOf("\r\n", StringComparison.Ordinal) >= 0 ? "\r\n" : "\n";
            string[] lines = text.Replace("\r\n", "\n").Replace("\r", "\n").Split('\n');
            for (int i = 0; i < lines.Length && i < 6; i++)
            {
                string t = lines[i].TrimStart('\uFEFF', ' ', '\t');
                if (t.StartsWith("版本 ", StringComparison.Ordinal))
                {
                    lines[i] = AgreementHeader;
                    return string.Join(nl, lines);
                }
            }
            int idx = text.IndexOf('\n');
            if (idx < 0) return text + nl + AgreementHeader;
            return text.Substring(0, idx + 1) + AgreementHeader + nl + text.Substring(idx + 1);
        }
    }
}
