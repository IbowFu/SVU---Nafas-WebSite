// GSAP + ScrollTrigger + Lenis in one minified ES module (wwwroot/lib/vendor.min.js).
// GSAP (incl. ScrollTrigger) is free to use under GSAP's standard license.
import { gsap } from 'gsap';
import { ScrollTrigger } from 'gsap/ScrollTrigger';
import Lenis from 'lenis';

gsap.registerPlugin(ScrollTrigger);

export { gsap, ScrollTrigger, Lenis };
