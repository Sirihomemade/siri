const siteUrl = "https://sirihomemade.com";
const defaultTitle = "Siri's Home Mades | Traditional Indian Sweets & Pickles";
const defaultDescription =
  "Discover traditional Indian sweets and pickles from Siri's Home Mades. Explore homestyle favourites, carefully prepared for your table and to share.";

type PageMetadata = {
  title: string;
  description: string;
};

const pageMetadata: Record<string, PageMetadata> = {
  "/": {
    title: defaultTitle,
    description: defaultDescription,
  },
  "/home": {
    title: defaultTitle,
    description: defaultDescription,
  },
  "/products": {
    title: "Shop Indian Sweets & Pickles | Siri's Home Mades",
    description:
      "Browse traditional Indian sweets and pickles from Siri's Home Mades, prepared with homestyle flavours and care.",
  },
  "/story": {
    title: "Our Story | Siri's Home Mades",
    description:
      "Learn how treasured family recipes and the warmth of an Indian kitchen inspire Siri's Home Mades sweets and pickles.",
  },
  "/contact": {
    title: "Contact Siri's Home Mades",
    description:
      "Get in touch with Siri's Home Mades for questions about our traditional Indian sweets, pickles, and orders.",
  },
};

const setMetaContent = (selector: string, content: string) => {
  const element = document.querySelector<HTMLMetaElement>(selector);
  if (element) element.content = content;
};

export function updateSeoMetadata(pathname: string): void {
  const path = pathname.replace(/\/+$/, "").toLowerCase() || "/";
  const isPrivate = /^\/(?:account|cart|checkout|wishlist|track-order|crm)(?:\/|$)/.test(path);
  let canonicalPath = path === "/home" ? "/" : path;
  let metadata = pageMetadata[path] || {
    title: defaultTitle,
    description: defaultDescription,
  };

  const categoryMatch = path.match(/^\/products\/([^/]+)$/);
  if (categoryMatch) {
    const category = categoryMatch[1]
      .replace(/-/g, " ")
      .replace(/\b[a-z]/g, (letter) => letter.toUpperCase());
    metadata = {
      title: `Shop ${category} | Siri's Home Mades`,
      description: `Explore ${category.toLowerCase()} from Siri's Home Mades, alongside traditional Indian sweets and pickles prepared with care.`,
    };
  }

  const productMatch = path.match(/^\/product\/([^/]+)$/);
  if (productMatch) {
    const productName = productMatch[1]
      .replace(/-/g, " ")
      .replace(/\b[a-z]/g, (letter) => letter.toUpperCase());
    metadata = {
      title: `${productName} | Siri's Home Mades`,
      description: `Discover ${productName} from Siri's Home Mades, alongside traditional Indian sweets and pickles prepared with care.`,
    };
  }

  if (isPrivate) {
    metadata = { title: defaultTitle, description: defaultDescription };
  }

  if (path === "/") canonicalPath = "/";
  const canonicalUrl = `${siteUrl}${canonicalPath === "/" ? "/" : canonicalPath}`;
  document.title = metadata.title;
  setMetaContent('meta[name="description"]', metadata.description);
  setMetaContent(
    'meta[name="robots"]',
    isPrivate ? "noindex, nofollow" : "index, follow",
  );
  setMetaContent('meta[property="og:title"]', metadata.title);
  setMetaContent('meta[property="og:description"]', metadata.description);
  setMetaContent('meta[property="og:url"]', canonicalUrl);
  setMetaContent('meta[name="twitter:title"]', metadata.title);
  setMetaContent('meta[name="twitter:description"]', metadata.description);

  const canonical = document.querySelector<HTMLLinkElement>('link[rel="canonical"]');
  if (canonical) canonical.href = canonicalUrl;
}
