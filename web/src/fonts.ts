/**
 * The three typefaces, served from this site (GDPR_PLAN.md G5).
 *
 * They used to come from Google Fonts, which meant every page view sent the
 * visitor's IP address to Google — the thing a Munich court awarded damages
 * for in 2022. Fontsource packages the same font files; Vite copies the woff2
 * files into /assets and they load from our own origin.
 *
 * Latin and Latin Extended only: they cover English and every EU language
 * written in the Latin alphabet. Each file's unicode-range means a browser
 * downloads only the subsets a page actually uses. The weights are exactly the
 * ones the old Google Fonts link asked for.
 */
import "@fontsource/space-grotesk/latin-500.css";
import "@fontsource/space-grotesk/latin-ext-500.css";
import "@fontsource/space-grotesk/latin-600.css";
import "@fontsource/space-grotesk/latin-ext-600.css";
import "@fontsource/space-grotesk/latin-700.css";
import "@fontsource/space-grotesk/latin-ext-700.css";
import "@fontsource/inter/latin-400.css";
import "@fontsource/inter/latin-ext-400.css";
import "@fontsource/inter/latin-500.css";
import "@fontsource/inter/latin-ext-500.css";
import "@fontsource/inter/latin-600.css";
import "@fontsource/inter/latin-ext-600.css";
import "@fontsource/ibm-plex-mono/latin-400.css";
import "@fontsource/ibm-plex-mono/latin-ext-400.css";
import "@fontsource/ibm-plex-mono/latin-500.css";
import "@fontsource/ibm-plex-mono/latin-ext-500.css";
