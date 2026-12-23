import { useEffect, useMemo, useRef, useState, type CSSProperties, type FormEvent, type ReactNode } from "react";
import {
  ArrowDown,   ArrowRight, ArrowUpRight, BookOpen, Box, Check, ChevronDown, ChevronLeft,
  ChevronRight, CircleHelp, CreditCard, Filter, Heart, Home, Instagram, LayoutDashboard, LayoutGrid, Leaf,
  LogOut, Mail, MapPin, Menu, MessageCircle, Minus, Package, Pencil, PhoneCall, Plus, Search, Send, Settings, Share2, ShieldCheck,
  ShoppingBag, SlidersHorizontal, Sparkles, Star, Truck, UserRound, Users, X, Youtube,
} from "lucide-react";
import { getCountries, getCountryCallingCode, parsePhoneNumberFromString } from "libphonenumber-js";
import { allCountries } from "country-region-data";
import { getDistricts, getStates } from "india-location-kit";
import "./phone-flags.scss";
import { apiUrl, request } from "./api-client";
import { updateSeoMetadata } from "./seo";

type Product = {
  id: string; name: string; category: string; price: number; price500: number; compareAt: number | null;
  image: string; description: string; stock: number; rating: number; badge: string;
};
type ReturnPolicy = { enabled: boolean; returnWindowDays: number };
type StoreShippingSettings = Omit<ReturnPolicy, "enabled"> & {
  customerReturnsEnabled: boolean;
  pickupPincode: string; packageLengthCm: number; packageBreadthCm: number; packageHeightCm: number;
};
type Customer = { id: string; name: string; username?: string; email: string; phone?: string; address?: string; createdAt?: string; role?: string };
type PackSize = "250g" | "500g";
type OrderItem = { productId: string; name: string; size?: PackSize; price: number; image: string; quantity: number };
type TrackingEvent = { eventId?: string; status: string; location?: string; description?: string; occurredAt: string };
type ReturnRequest = {
  status: string; reason: string; requestedAtUtc: string; resolution?: string; rejectionReason?: string;
  awbCode?: string; courierName?: string; trackingUrl?: string; trackingHistory?: TrackingEvent[];
  shiprocketShipmentId?: string; pickupRequested?: boolean;
  replacementShipment?: { awbCode?: string; courierName?: string; trackingUrl?: string; trackingHistory?: TrackingEvent[] };
};
type Order = {
  id: string; customer: string; email: string; address: string; items: OrderItem[];
  total: number; subtotal?: number; deliveryFee?: number; discountAmount?: number; gstAmount?: number;
  status: string; createdAt: string; paymentId?: string;
  shipping?: CheckoutDetails; shiprocketOrderId?: string; shiprocketShipmentId?: string;
  shiprocketChannelOrderId?: string; shiprocketStatus?: string; pickupRequested?: boolean;
  awbCode?: string; trackingUrl?: string; courierName?: string; trackingHistory?: TrackingEvent[];
  estimatedDeliveryDays?: string; estimatedDeliveryDate?: string;
  shiprocketCourierCompanyId?: number; deliveredAtUtc?: string; returnRequest?: ReturnRequest;
  notificationStatus?: NotificationStatus;
};
type CheckoutDetails = {
  firstName: string; lastName: string; email: string; phone: string;
  address1: string; address2: string; landmark: string; city: string;
  state: string; country: string; pincode: string;
};
type CheckoutQuote = {
  items: Array<{
    productId: string; name: string; image: string; size: PackSize;
    quantity: number; unitPrice: number; lineTotal: number;
  }>;
  pricing: {
    subtotal: number; deliveryFee: number; discountAmount: number; couponCode: string | null;
    gstRate: number; gstAmount: number; pricesIncludeGst: boolean; total: number;
  };
  shippingOption: {
    courierName: string;
    courierCompanyId: number;
    amount: number;
    estimatedDeliveryDays: string | null;
    estimatedDeliveryDate: string | null;
  } | null;
};
type User = Customer;
type CartLine = { product: Product; size: PackSize; quantity: number };
type Page = "shop" | "story" | "contact" | "cart" | "wishlist" | "tracking" | "dashboard" | "products" | "orders" | "customers" | "announcement" | "footer" | "shipping";
type Modal = "account" | "checkout" | "payment-confirmation" | "product" | "add-to-bag" | "contact" | null;
type CartFlight = { image: string; destination: "cart" | "wishlist"; left: number; top: number; width: number; height: number; deltaX: number; deltaY: number };
type CartFlightStyle = CSSProperties & { "--fly-x": string; "--fly-y": string };

function formatCheckoutDeliveryEstimate(option: CheckoutQuote["shippingOption"]): string {
  if (!option) return "To be confirmed";
  if (option.estimatedDeliveryDate) {
    return new Intl.DateTimeFormat("en-IN", {
      day: "numeric",
      month: "short",
      year: "numeric",
    }).format(new Date(option.estimatedDeliveryDate));
  }
  if (!option.estimatedDeliveryDays) return "To be confirmed";
  return /day/i.test(option.estimatedDeliveryDays)
    ? option.estimatedDeliveryDays
    : `${option.estimatedDeliveryDays} days`;
}

type NotificationStatus = { shipment: "created" | "not_configured" | "failed"; emails: { customer: string; admin: string } };
type RazorpayPaymentResponse = { razorpay_order_id: string; razorpay_payment_id: string; razorpay_signature: string };
type PaymentVerificationResult = {
  paymentStatus: "Paid" | "Pending" | "Failed";
  message: string;
  orderCreationStatus: string;
  orderId?: string | null;
  order?: Order | null;
};
type PaymentVerificationProof = {
  razorpayOrderId: string;
  razorpayPaymentId: string;
  razorpaySignature: string;
};
type PendingPaymentVerification = {
  proof: PaymentVerificationProof;
  result: PaymentVerificationResult;
};
type PaymentOverview = {
  counts: { paid: number; failed: number; pending: number; refunded: number };
  recent: Array<{ receipt: string; orderId?: string; status: string; total: number; createdAt: string; failureAttempts: number }>;
};
type AnnouncementItem = { id: string; text: string; image: string; link: string };
type AnnouncementConfig = {
  enabled: boolean;
  height: number;
  speedSeconds: number;
  backgroundColor: string;
  textColor: string;
  fontSize: number;
  items: AnnouncementItem[];
};
type StorefrontFooterSettings = {
  newsletterEmail: string;
  socialLinks: Array<{ id: string; platform: string; url: string }>;
};
type ProductSearchAnalytics = {
  periodDays: number;
  totalSearches: number;
  uniqueBrowsers: number;
  products: Array<{ productId: string; productName: string; searches: number; uniqueBrowsers: number }>;
};
type RazorpayCheckoutOptions = {
  key: string; amount: number; currency: string; name: string; description: string;
  order_id: string; prefill: { name: string; email: string; contact: string };
  theme: { color: string }; handler: (response: RazorpayPaymentResponse) => void | Promise<void>;
  modal: { ondismiss: () => void };
};
type RazorpayCheckoutInstance = {
  open: () => void;
  on: (event: "payment.failed", handler: (response: { error?: { description?: string; metadata?: { order_id?: string; payment_id?: string } } }) => void) => void;
};
type AppRoute = {
  page: Page;
  category?: string;
  section?: string;
  productSlug?: string;
  modal?: Exclude<Modal, "product" | "add-to-bag" | null>;
};

declare global {
  interface Window {
    Razorpay?: new (options: RazorpayCheckoutOptions) => RazorpayCheckoutInstance;
  }
}

const PRODUCT_CATEGORIES = ["Sweets", "Veg Pickles", "Non-Veg Pickles"];
const countryNames = new Intl.DisplayNames(["en"], { type: "region" });
const PHONE_COUNTRIES = getCountries().map((countryCode) => ({
  countryCode,
  name: countryNames.of(countryCode) || countryCode,
  callingCode: `+${getCountryCallingCode(countryCode)}`,
})).sort((first, second) => first.name.localeCompare(second.name, "en"));
type PhoneCountry = (typeof PHONE_COUNTRIES)[number];
const INDIA_STATES = getStates().slice().sort((first, second) => first.name.localeCompare(second.name, "en"));
function getPhoneValidationError(phone: string, countryCode: PhoneCountry["countryCode"]) {
  if (!phone.trim()) return "Enter your phone number.";
  const parsedPhone = parsePhoneNumberFromString(phone, countryCode);
  const isInternational = /^\s*(?:\+|00)/.test(phone);
  const enteredDigits = phone.replace(/\D/g, "");
  const hasExpectedLength = isInternational || enteredDigits.length === parsedPhone?.nationalNumber.length;
  const country = PHONE_COUNTRIES.find((item) => item.countryCode === countryCode) || PHONE_COUNTRIES[0];
  return parsedPhone?.isValid() && hasExpectedLength ? "" : `Enter a valid phone number for ${country.name}.`;
}
const PUBLIC_SUPPORT_EMAIL = String(import.meta.env.VITE_PUBLIC_SUPPORT_EMAIL || "").trim();
const PUBLIC_WHATSAPP_NUMBER = String(import.meta.env.VITE_PUBLIC_WHATSAPP_NUMBER || "").replace(/\D/g, "");

const FREE_SHIPPING_THRESHOLD = 999;
const PRODUCT_SEARCH_VISITOR_KEY = "northstar-search-visitor";
const money = (value: number) => new Intl.NumberFormat("en-IN", { style: "currency", currency: "INR", maximumFractionDigits: 0 }).format(value);
const moneyExact = (value: number) => new Intl.NumberFormat("en-IN", { style: "currency", currency: "INR", minimumFractionDigits: 2, maximumFractionDigits: 2 }).format(value);
const imageFallback = "https://images.unsplash.com/photo-1490312278390-ab64016e0aa9?auto=format&fit=crop&w=900&q=80";
const catalogImageByName: Record<string, string> = {
  tiramisu: "/product-images/01_tiramisu.jpg",
  apricot_delight: "/product-images/02_apricot_delight.jpg",
  ragi_ghee_laddu: "/product-images/03_ragi_ghee_laddu.jpg",
  coconut_ghee_laddu: "/product-images/04_coconut_ghee_laddu.jpg",
  rava_ghee_laddu: "/product-images/05_rava_ghee_laddu.jpg",
  nippattu: "/product-images/06_nippattu.jpg",
  kaaralu: "/product-images/07_kaaralu.jpg",
  motichoor_laddu: "/product-images/08_motichoor_laddu.jpg",
  amla_pickle: "/product-images/09_amla_pickle.jpg",
  red_chilli_pickle: "/product-images/10_red_chilli_pickle.jpg",
  mango_pickle: "/product-images/11_mango_pickle.jpg",
  lemon_pickle: "/product-images/12_lemon_pickle.jpg",
  gongura_pickle: "/product-images/13_gongura_pickle.jpg",
  drumstick_pickle: "/product-images/14_drumstick_pickle.jpg",
  boneless_chicken_pickle: "/product-images/15_boneless_chicken_pickle.jpg",
  chicken_pickle: "/product-images/16_chicken_pickle.jpg",
  mutton_pickle: "/product-images/17_mutton_pickle.jpg",
};
const catalogImageFor = (name: string) =>
  catalogImageByName[name.toLowerCase().trim().replace(/[^a-z0-9]+/g, "_").replace(/^_|_$/g, "")];
const packPrice = (product: Product, size: PackSize) => size === "500g" ? product.price500 : product.price;
const slugify = (value: string) => value.toLowerCase().trim().replace(/&/g, "and").replace(/[^a-z0-9]+/g, "-").replace(/^-|-$/g, "");
const whatsAppLink = (phone: string, message: string) =>
  `https://wa.me/${phone.replace(/\D/g, "")}?text=${encodeURIComponent(message)}`;

function getProductSearchVisitorId() {
  const existing = localStorage.getItem(PRODUCT_SEARCH_VISITOR_KEY);
  if (existing) return existing;
  const visitorId = crypto.randomUUID();
  localStorage.setItem(PRODUCT_SEARCH_VISITOR_KEY, visitorId);
  return visitorId;
}

function resolveAppRoute(pathname: string): AppRoute {
  const path = pathname.replace(/\/+$/, "").toLowerCase() || "/";
  if (path === "/" || path === "/home") return { page: "shop", section: "home" };
  if (path === "/products") return { page: "shop", section: "collection" };
  if (path.startsWith("/products/")) {
    const categorySlug = path.slice("/products/".length);
    return { page: "shop", section: "collection", category: PRODUCT_CATEGORIES.find((item) => slugify(item) === categorySlug) || "All" };
  }
  const productMatch = path.match(/^\/product\/([^/]+)$/);
  if (productMatch) return { page: "shop", section: "collection", productSlug: productMatch[1] };
  if (path === "/story") return { page: "story" };
  if (path === "/contact") return { page: "contact" };
  if (path === "/track-order") return { page: "tracking" };
  if (path === "/wishlist") return { page: "wishlist" };
  if (path === "/account") return { page: "shop", modal: "account" };
  if (path === "/cart") return { page: "cart" };
  if (path === "/checkout") return { page: "cart", modal: "checkout" };
  if (path === "/crm/login") return { page: "dashboard", modal: "account" };
  if (path === "/crm") return { page: "dashboard" };
  if (path === "/crm/products") return { page: "products" };
  if (path === "/crm/orders") return { page: "orders" };
  if (path === "/crm/customers") return { page: "customers" };
  if (path === "/crm/announcement") return { page: "announcement" };
  if (path === "/crm/footer") return { page: "footer" };
  if (path === "/crm/shipping") return { page: "shipping" };
  return { page: "shop", section: "home" };
}

const isOverlayRoute = (pathname: string) =>
  pathname === "/account" || pathname === "/checkout" ||
  pathname === "/crm/login" || pathname.startsWith("/product/");

function BrandLogo({ variant = "dark", className = "", markSrc = "/siris-home-mades-mark.png" }: { variant?: "dark" | "light"; className?: string; markSrc?: string }) {
  return <span className={`brand-logo brand-${variant} ${className}`}>
    <img className="brand-mark" src={markSrc} alt="" />
    <span className="brand-wording"><strong>Siri’s</strong><small>Home Mades</small></span>
  </span>;
}

function PhoneCountryCodePicker({
  countryCode,
  onCountryChange,
  callingCodeFieldName = "countryCode",
}: {
  countryCode?: PhoneCountry["countryCode"];
  onCountryChange?: (countryCode: PhoneCountry["countryCode"]) => void;
  callingCodeFieldName?: string;
} = {}) {
  const [localSelectedCountry, setLocalSelectedCountry] = useState(() =>
    PHONE_COUNTRIES.find((country) => country.countryCode === "IN") || PHONE_COUNTRIES[0],
  );
  const selectedCountry = PHONE_COUNTRIES.find((country) => country.countryCode === countryCode) || localSelectedCountry;
  const [open, setOpen] = useState(false);
  const [search, setSearch] = useState("");
  const pickerRef = useRef<HTMLDivElement>(null);
  const triggerRef = useRef<HTMLButtonElement>(null);
  const filteredCountries = useMemo(() => {
    const query = search.trim().toLocaleLowerCase();
    return query
      ? PHONE_COUNTRIES.filter((country) =>
        country.name.toLocaleLowerCase().includes(query) ||
        country.countryCode.toLocaleLowerCase().includes(query) ||
        country.callingCode.includes(query),
      )
      : PHONE_COUNTRIES;
  }, [search]);

  useEffect(() => {
    if (!open) return;
    const handlePointerDown = (event: PointerEvent) => {
      if (!pickerRef.current?.contains(event.target as Node)) setOpen(false);
    };
    const handleKeyDown = (event: KeyboardEvent) => {
      if (event.key === "Escape") {
        setOpen(false);
        triggerRef.current?.focus();
      }
    };
    document.addEventListener("pointerdown", handlePointerDown);
    document.addEventListener("keydown", handleKeyDown);
    return () => {
      document.removeEventListener("pointerdown", handlePointerDown);
      document.removeEventListener("keydown", handleKeyDown);
    };
  }, [open]);

  return <div className="phone-country-picker" ref={pickerRef}>
    <input type="hidden" name={callingCodeFieldName} value={selectedCountry.callingCode} />
    <button
      ref={triggerRef}
      type="button"
      className="phone-country-trigger"
      aria-label={`Country calling code: ${selectedCountry.name} ${selectedCountry.callingCode}`}
      aria-haspopup="listbox"
      aria-expanded={open}
      aria-controls="phone-country-options"
      onClick={() => setOpen((current) => !current)}
    >
      <span className="phone-country-selected"><span className={`phone-country-flag fi fi-${selectedCountry.countryCode.toLowerCase()}`} aria-hidden="true" />{selectedCountry.callingCode}</span>
      <ChevronDown size={14} aria-hidden="true" />
    </button>
    {open && <div className="phone-country-menu">
      <input
        autoFocus
        className="phone-country-search"
        type="search"
        aria-label="Search countries"
        placeholder="Search countries"
        value={search}
        onChange={(event) => setSearch(event.target.value)}
      />
      <div className="phone-country-options" id="phone-country-options" role="listbox" aria-label="Countries">
        {filteredCountries.map((country) => <button
          key={country.countryCode}
          type="button"
          role="option"
          aria-selected={country.countryCode === selectedCountry.countryCode}
          className="phone-country-option"
          onClick={() => {
            if (onCountryChange) onCountryChange(country.countryCode);
            else setLocalSelectedCountry(country);
            setOpen(false);
            setSearch("");
            triggerRef.current?.focus();
          }}
        >
          <span className={`phone-country-flag fi fi-${country.countryCode.toLowerCase()}`} aria-hidden="true" />
          <span className="phone-country-name">{country.name}</span>
          <span className="phone-country-dial-code">{country.callingCode}</span>
        </button>)}
        {filteredCountries.length === 0 && <span className="phone-country-empty">No countries found.</span>}
      </div>
    </div>}
  </div>;
}

let razorpayScript: Promise<void> | null = null;
function loadRazorpay(): Promise<void> {
  if (window.Razorpay) return Promise.resolve();
  if (!razorpayScript) {
    razorpayScript = new Promise((resolve, reject) => {
      const script = document.createElement("script");
      script.src = "https://checkout.razorpay.com/v1/checkout.js";
      script.async = true;
      script.onload = () => resolve();
      script.onerror = () => {
        razorpayScript = null;
        reject(new Error("Razorpay checkout could not be loaded. Check your connection and try again."));
      };
      document.head.appendChild(script);
    });
  }
  return razorpayScript;
}

function App() {
  const [pathname, setPathname] = useState(() => window.location.pathname === "/" ? "/home" : window.location.pathname);
  const route = useMemo(() => resolveAppRoute(pathname), [pathname]);
  const page = route.page;
  const isStorefrontPage = page === "shop" || page === "story" || page === "contact" || page === "cart" || page === "wishlist" || page === "tracking";
  const previousRoutePathRef = useRef(pathname);
  const isReloadNavigationRef = useRef(
    (window.performance.getEntriesByType("navigation")[0] as PerformanceNavigationTiming | undefined)?.type === "reload",
  );
  const returnPathRef = useRef(
    route.productSlug ? "/products" : page !== "shop" && page !== "cart" && page !== "wishlist" && page !== "tracking" ? "/crm" : "/home",
  );
  const [products, setProducts] = useState<Product[]>([]);
  const [featuredImageIndex, setFeaturedImageIndex] = useState(0);
  const [orders, setOrders] = useState<Order[]>([]);
  const [customers, setCustomers] = useState<Customer[]>([]);
  const [paymentOverview, setPaymentOverview] = useState<PaymentOverview | null>(null);
  const [productSearchAnalytics, setProductSearchAnalytics] = useState<ProductSearchAnalytics | null>(null);
  const [announcement, setAnnouncement] = useState<AnnouncementConfig>({
    enabled: true,
    height: 46,
    speedSeconds: 42,
    backgroundColor: "#173d21",
    textColor: "#f8f2d8",
    fontSize: 11,
    items: [
      { id: "care", text: "Traditional sweets & pickles, made with care", image: "", link: "" },
      { id: "shipping", text: "Free shipping over ₹999", image: "", link: "" },
      { id: "homemade", text: "Pure & Homemade", image: "", link: "" },
      { id: "tradition", text: "Taste the Tradition", image: "", link: "" },
    ],
  });
  const [footerSettings, setFooterSettings] = useState<StorefrontFooterSettings>({
    newsletterEmail: "",
    socialLinks: [],
  });
  const [returnPolicy, setReturnPolicy] = useState<ReturnPolicy>({ enabled: false, returnWindowDays: 7 });
  const [shippingSettings, setShippingSettings] = useState<StoreShippingSettings>({
    customerReturnsEnabled: false,
    returnWindowDays: 7,
    pickupPincode: "560015",
    packageLengthCm: 0,
    packageBreadthCm: 0,
    packageHeightCm: 0,
  });
  const [user, setUser] = useState<User | null>(null);
  const [favorites, setFavorites] = useState<string[]>(() => {
    try { return JSON.parse(localStorage.getItem("northstar-favorites") || "[]") as string[]; }
    catch { return []; }
  });
  const [checkoutBusy, setCheckoutBusy] = useState(false);
  const [checkoutShipping, setCheckoutShipping] = useState<CheckoutDetails | null>(null);
  const [checkoutQuote, setCheckoutQuote] = useState<CheckoutQuote | null>(null);
  const [pendingPaymentVerification, setPendingPaymentVerification] = useState<PendingPaymentVerification | null>(null);
  const [confirmationOrder, setConfirmationOrder] = useState<Order | null>(null);
  const [cart, setCart] = useState<CartLine[]>(() => {
    try {
      const saved = JSON.parse(localStorage.getItem("northstar-cart") || "[]") as Array<CartLine & { size?: PackSize }>;
      return saved.map((line) => ({ ...line, size: line.size === "500g" ? "500g" : "250g" }));
    } catch { return []; }
  });
  const [mobileNavOpen, setMobileNavOpen] = useState(false);
  const [modal, setModal] = useState<Modal>(route.modal || null);
  const [editingProduct, setEditingProduct] = useState<Product | null>(null);
  const [selectedProduct, setSelectedProduct] = useState<Product | null>(null);
  const [selectedSize, setSelectedSize] = useState<PackSize>("250g");
  const [selectedQuantity, setSelectedQuantity] = useState(1);
  const [addSource, setAddSource] = useState<{ left: number; top: number; width: number; height: number } | null>(null);
  const [cartFlight, setCartFlight] = useState<CartFlight | null>(null);
  const [toast, setToast] = useState("");
  const [query, setQuery] = useState("");
  const [category, setCategory] = useState(route.category || "All");
  const [filtersOpen, setFiltersOpen] = useState(false);
  const [availabilityFilter, setAvailabilityFilter] = useState<"all" | "in-stock" | "out-of-stock">("all");
  const [priceFilter, setPriceFilter] = useState<"all" | "under-100" | "100-200" | "over-200">("all");
  const [sortOrder, setSortOrder] = useState<"featured" | "price-low" | "price-high" | "name">("featured");
  const [orderSearch, setOrderSearch] = useState("");
  const [orderIdSearch, setOrderIdSearch] = useState("");
  const [orderResults, setOrderResults] = useState<Order[] | null>(null);
  const [loading, setLoading] = useState(true);
  const [catalogLoaded, setCatalogLoaded] = useState(false);
  const [shippingPendingId, setShippingPendingId] = useState<string | null>(null);
  const [trackingPendingId, setTrackingPendingId] = useState<string | null>(null);
  const [returnPendingId, setReturnPendingId] = useState<string | null>(null);
  const [returnTrackingPendingId, setReturnTrackingPendingId] = useState<string | null>(null);
  const [returnReviewPendingId, setReturnReviewPendingId] = useState<string | null>(null);
  const [exchangeTrackingPendingId, setExchangeTrackingPendingId] = useState<string | null>(null);
  const [searchAnalyticsLoading, setSearchAnalyticsLoading] = useState(false);
  const filterAnchorRef = useRef<HTMLDivElement>(null);

  const refresh = async (viewer: User | null = user) => {
    const nextProducts = (await request<Product[]>("/ShmProducts")).map((product) => ({
      ...product,
      image: catalogImageFor(product.name) || product.image,
    }));
    const nextAnnouncement = await request<AnnouncementConfig>("/storefront/announcement");
    const nextFooterSettings = await request<StorefrontFooterSettings>("/storefront/footer-settings");
    const nextReturnPolicy = await request<ReturnPolicy>("/storefront/shipping-policy");
    let nextShippingSettings: StoreShippingSettings | null = null;
    let nextOrders: Order[] = [];
    let nextCustomers: Customer[] = [];
    let nextPaymentOverview: PaymentOverview | null = null;
    let nextProductSearchAnalytics: ProductSearchAnalytics | null = null;
    if (viewer?.role === "admin") {
      [nextOrders, nextCustomers, nextPaymentOverview, nextProductSearchAnalytics, nextShippingSettings] = await Promise.all([
        request<Order[]>("/orders/all"),
        request<Customer[]>("/customers"),
        request<PaymentOverview>("/crm/payment-overview"),
        request<ProductSearchAnalytics>("/crm/search-analytics"),
        request<StoreShippingSettings>("/crm/shipping-settings"),
      ]);
    }
    setProducts(nextProducts);
    setAnnouncement(nextAnnouncement);
    setFooterSettings(nextFooterSettings);
    setReturnPolicy(nextReturnPolicy);
    if (nextShippingSettings) setShippingSettings(nextShippingSettings);
    setOrders(nextOrders);
    setCustomers(nextCustomers);
    setPaymentOverview(nextPaymentOverview);
    setProductSearchAnalytics(nextProductSearchAnalytics);
    setCatalogLoaded(true);
  };

  const saveAnnouncement = async (nextAnnouncement: AnnouncementConfig) => {
    const saved = await request<AnnouncementConfig>("/crm/storefront/announcement", {
      method: "PATCH",
      body: JSON.stringify(nextAnnouncement),
    });
    setAnnouncement(saved);
    notify("Announcement bar updated");
  };

  const saveFooterSettings = async (nextSettings: StorefrontFooterSettings) => {
    const saved = await request<StorefrontFooterSettings>("/crm/storefront/footer-settings", {
      method: "PATCH",
      body: JSON.stringify(nextSettings),
    });
    setFooterSettings(saved);
    notify("Footer settings updated");
  };

  const saveShippingSettings = async (nextSettings: StoreShippingSettings) => {
    const saved = await request<StoreShippingSettings>("/crm/shipping-settings", {
      method: "PATCH",
      body: JSON.stringify(nextSettings),
    });
    setShippingSettings(saved);
    setReturnPolicy({ enabled: saved.customerReturnsEnabled, returnWindowDays: saved.returnWindowDays });
    notify("Shipping and return settings updated");
  };

  const refreshProductSearchAnalytics = async () => {
    setSearchAnalyticsLoading(true);
    try {
      setProductSearchAnalytics(await request<ProductSearchAnalytics>("/crm/search-analytics"));
    } catch (error) {
      setToast((error as Error).message);
    } finally {
      setSearchAnalyticsLoading(false);
    }
  };

  useEffect(() => {
    refresh().catch((error: Error) => setToast(error.message)).finally(() => setLoading(false));
    const googleCode = new URLSearchParams(window.location.search).get("google_code");
    if (googleCode) {
      window.history.replaceState({}, "", window.location.pathname);
      request<{ customer: User; token: string }>("/auth/google/exchange", {
        method: "POST", body: JSON.stringify({ code: googleCode }),
      }).then((result) => {
        localStorage.setItem("northstar-token", result.token);
        setUser(result.customer);
        return refresh(result.customer);
      }).then(() => setToast("Welcome! You’re signed in with Google."))
        .catch((error: Error) => setToast(error.message));
    }
    const token = localStorage.getItem("northstar-token");
    if (token && !googleCode) request<User>("/auth/me").then((nextUser) => {
      setUser(nextUser);
      return nextUser.role === "admin" ? refresh(nextUser) : undefined;
    }).catch(() => localStorage.removeItem("northstar-token"));
  }, []);
  useEffect(() => { localStorage.setItem("northstar-cart", JSON.stringify(cart)); }, [cart]);
  useEffect(() => { localStorage.setItem("northstar-favorites", JSON.stringify(favorites)); }, [favorites]);
  useEffect(() => {
    if (!filtersOpen) return;
    const handlePointerDown = (event: PointerEvent) => {
      if (!(event.target instanceof Node) || !filterAnchorRef.current?.contains(event.target)) setFiltersOpen(false);
    };
    const handleFilterKey = (event: KeyboardEvent) => {
      if (event.key === "Escape") setFiltersOpen(false);
    };
    document.addEventListener("pointerdown", handlePointerDown);
    document.addEventListener("keydown", handleFilterKey);
    return () => {
      document.removeEventListener("pointerdown", handlePointerDown);
      document.removeEventListener("keydown", handleFilterKey);
    };
  }, [filtersOpen]);
  useEffect(() => {
    const searchTerm = query.trim();
    if (!catalogLoaded || searchTerm.length < 2) return;
    const timer = window.setTimeout(() => {
      try {
        request<{ recorded: boolean }>("/product-searches", {
          method: "POST",
          body: JSON.stringify({ query: searchTerm, visitorId: getProductSearchVisitorId() }),
        }).catch((error: Error) => console.error("Product search analytics could not be recorded.", error));
      } catch (error) {
        console.error("Product search analytics could not be recorded.", error);
      }
    }, 500);
    return () => window.clearTimeout(timer);
  }, [catalogLoaded, query]);
  useEffect(() => {
    if (!catalogLoaded) return;
    const productsById = new Map(products.map((product) => [product.id, product] as const));
    setCart((current) => {
      const quantities = new Map<string, number>();
      return current.flatMap((line) => {
        const product = productsById.get(line.product.id);
        if (!product) return [];
        const quantity = Math.min(line.quantity, product.stock - (quantities.get(product.id) || 0));
        if (quantity <= 0) return [];
        quantities.set(product.id, (quantities.get(product.id) || 0) + quantity);
        return [{ ...line, product, quantity }];
      });
    });
  }, [products, catalogLoaded]);
  useEffect(() => {
    if (!toast) return;
    const timer = window.setTimeout(() => setToast(""), 3400);
    return () => window.clearTimeout(timer);
  }, [toast]);
  useEffect(() => {
    const handleShortcut = (event: KeyboardEvent) => {
      if ((event.metaKey || event.ctrlKey) && event.key.toLowerCase() === "k") {
        event.preventDefault();
        setMobileNavOpen(false);
        navigateTo("/products");
        window.setTimeout(() => document.getElementById("product-search")?.focus({ preventScroll: true }), 0);
      }
      if (event.key === "Escape") setMobileNavOpen(false);
    };
    window.addEventListener("keydown", handleShortcut);
    return () => window.removeEventListener("keydown", handleShortcut);
  }, []);
  const categories = useMemo(() => ["All", ...new Set([...PRODUCT_CATEGORIES, ...products.map((product) => product.category)])], [products]);
  const availableImageProducts = useMemo(() => {
    const available = products.filter((product) => product.stock > 0 && Boolean(product.image?.trim()));
    const ordered = [
      ...available.filter((product) => /pickle/i.test(product.category)),
      ...available.filter((product) => !/pickle/i.test(product.category)),
    ];
    const seenImages = new Set<string>();
    return ordered.filter((product) => {
      if (seenImages.has(product.image)) return false;
      seenImages.add(product.image);
      return true;
    });
  }, [products]);
  const filtersActive = category !== "All" || availabilityFilter !== "all" || priceFilter !== "all";
  const visibleProducts = useMemo(() => products.filter((product) => {
    const matchesCategory = category === "All" || product.category === category;
    const matchesQuery = `${product.name} ${product.category}`.toLowerCase().includes(query.trim().toLowerCase());
    const matchesAvailability = availabilityFilter === "all" ||
      (availabilityFilter === "in-stock" ? product.stock > 0 : product.stock <= 0);
    const matchesPrice = priceFilter === "all" ||
      (priceFilter === "under-100" ? product.price < 100 :
        priceFilter === "100-200" ? product.price >= 100 && product.price <= 200 : product.price > 200);
    return matchesCategory && matchesQuery && matchesAvailability && matchesPrice;
  }).sort((first, second) => {
    if (sortOrder === "price-low") return first.price - second.price || first.name.localeCompare(second.name);
    if (sortOrder === "price-high") return second.price - first.price || first.name.localeCompare(second.name);
    if (sortOrder === "name") return first.name.localeCompare(second.name);
    return 0;
  }), [products, category, query, availabilityFilter, priceFilter, sortOrder]);
  useEffect(() => {
    if (window.matchMedia("(prefers-reduced-motion: reduce)").matches || typeof IntersectionObserver === "undefined") return;
    const revealTargets = document.querySelectorAll<HTMLElement>(
      ".storefront > section, .story-content > section, .contact-content > *, .contact-layout > *, .cart-page-shell > nav, .cart-page-shell > header, .cart-page-layout > *, .wishlist-product, .tracking-card, .admin-page-heading, .stat-grid > *, .dashboard-grid > *, .admin-card",
    );
    const observer = new IntersectionObserver((entries, currentObserver) => {
      entries.forEach((entry) => {
        if (!entry.isIntersecting) return;
        entry.target.classList.add("motion-visible");
        currentObserver.unobserve(entry.target);
      });
    }, { threshold: 0.08 });
    revealTargets.forEach((target) => {
      target.classList.add("motion-reveal");
      observer.observe(target);
    });
    return () => {
      observer.disconnect();
      revealTargets.forEach((target) => target.classList.remove("motion-reveal", "motion-visible"));
    };
  }, [pathname, products.length, orders.length, customers.length]);
  const cartCount = cart.reduce((total, line) => total + line.quantity, 0);
  const subtotal = cart.reduce((total, line) => total + packPrice(line.product, line.size) * line.quantity, 0);
  const wishlistProducts = useMemo(
    () => products.filter((product) => favorites.includes(product.id)),
    [products, favorites],
  );
  useEffect(() => {
    setFeaturedImageIndex(0);
  }, [availableImageProducts]);
  useEffect(() => {
    if (availableImageProducts.length < 2) return;
    const timer = window.setInterval(() => {
      setFeaturedImageIndex((index) => (index + 1) % availableImageProducts.length);
    }, 30_000);
    return () => window.clearInterval(timer);
  }, [availableImageProducts.length]);
  const heroProduct = availableImageProducts[featuredImageIndex] || null;
  const footerLeftProduct = availableImageProducts.length
    ? availableImageProducts[(featuredImageIndex + 1) % availableImageProducts.length]
    : null;
  const footerRightProduct = availableImageProducts.length
    ? availableImageProducts[(featuredImageIndex + 2) % availableImageProducts.length]
    : null;
  const notify = (message: string) => setToast(message);
  const submitNewsletterRequest = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    const mobileNumber = String(new FormData(event.currentTarget).get("mobileNumber") || "").trim();
    const recipient = footerSettings.newsletterEmail.trim() || PUBLIC_SUPPORT_EMAIL;
    if (!recipient) {
      notify("Newsletter contact is not configured. Add an email in CRM → Footer & socials.");
      return;
    }

    const subject = encodeURIComponent("Subscribe me to Siri's Home Mades mobile updates");
    const body = encodeURIComponent(`Please add ${mobileNumber} to the Siri's Home Mades mobile updates list.`);
    window.location.href = `mailto:${recipient}?subject=${subject}&body=${body}`;
    notify("Your email app is opening. Send the message to request mobile updates.");
    event.currentTarget.reset();
  };

  const navigateTo = (path: string, replace = false) => {
    if (!isOverlayRoute(pathname)) returnPathRef.current = pathname || "/home";
    if (window.location.pathname !== path) {
      const state = isOverlayRoute(path) ? { appOverlayRoute: true } : { appRoute: true };
      if (replace) window.history.replaceState(state, "", path);
      else window.history.pushState(state, "", path);
    }
    setPathname(path);
    setMobileNavOpen(false);
  };
  const scrollToSection = (section: string, behavior: ScrollBehavior) => {
    if (section === "home") {
      window.scrollTo({ top: 0, left: 0, behavior });
      return;
    }
    document.getElementById(section)?.scrollIntoView({ behavior, block: "start" });
  };
  const closeRouteModal = () => {
    if (window.history.state?.appOverlayRoute) {
      window.history.back();
      return;
    }
    navigateTo(returnPathRef.current);
  };

  useEffect(() => {
    const previousScrollRestoration = window.history.scrollRestoration;
    window.history.scrollRestoration = "manual";
    if (window.location.pathname === "/" && pathname === "/home") {
      window.history.replaceState({ appRoute: true }, "", "/home");
    }
    const handlePopState = () => setPathname(window.location.pathname);
    window.addEventListener("popstate", handlePopState);
    return () => {
      window.removeEventListener("popstate", handlePopState);
      window.history.scrollRestoration = previousScrollRestoration;
    };
  }, []);
  useEffect(() => {
    updateSeoMetadata(pathname);
  }, [pathname]);
  useEffect(() => {
    setMobileNavOpen(false);
    if (route.productSlug) {
      setCategory("All");
      return;
    }

    setCategory(route.category || "All");
    setSelectedProduct(null);
    setModal(route.modal || null);
  }, [pathname, route.productSlug, route.category, route.modal]);

  useEffect(() => {
    if (!route.productSlug || !catalogLoaded) return;
    const product = products.find((item) => slugify(item.name) === route.productSlug);
    if (!product) {
      setToast("That product could not be found.");
      navigateTo("/products", true);
      return;
    }
    setSelectedProduct(product);
    setSelectedSize("250g");
    setSelectedQuantity(1);
    setModal("add-to-bag");
  }, [route.productSlug, catalogLoaded, products]);

  useEffect(() => {
    const pathChanged = pathname !== previousRoutePathRef.current;
    if (pathChanged) previousRoutePathRef.current = pathname;
    if (!pathChanged && isReloadNavigationRef.current) return;

    if (route.section) {
      const section = route.section;
      const timer = window.setTimeout(() => {
        scrollToSection(section, "smooth");
      }, 0);
      return () => window.clearTimeout(timer);
    }

    if (pathChanged) window.scrollTo({ top: 0, left: 0, behavior: "auto" });
  }, [pathname, route.section]);

  const openProductOptions = (product: Product, source: HTMLElement) => {
    const imageButton = source.closest(".product-card")?.querySelector(".product-image");
    const imageElement = imageButton instanceof HTMLElement ? imageButton : source;
    const rect = imageElement.getBoundingClientRect();
    setAddSource({ left: rect.left, top: rect.top, width: rect.width, height: rect.height });
    setSelectedProduct(product);
    setSelectedSize("250g");
    setSelectedQuantity(1);
    navigateTo(`/product/${slugify(product.name)}`);
  };
  const addToCart = (product: Product, size: PackSize, quantity: number, closeAfterAdd = true, flightSource?: HTMLElement) => {
    const inCart = cart.filter((line) => line.product.id === product.id).reduce((total, line) => total + line.quantity, 0);
    const acceptedQuantity = Math.min(quantity, Math.max(0, product.stock - inCart));
    if (!acceptedQuantity) { notify("There isn’t enough stock left for another pack."); return; }
    setCart((current) => {
      const line = current.find((item) => item.product.id === product.id && item.size === size);
      return line
        ? current.map((item) => item.product.id === product.id && item.size === size ? { ...item, quantity: item.quantity + acceptedQuantity } : item)
        : [...current, { product, size, quantity: acceptedQuantity }];
    });
    const bag = document.querySelector(".bag-button");
    const source = flightSource
      ? flightSource.closest(".wishlist-product")?.querySelector(".wishlist-product-image-wrap") || flightSource
      : addSource ? null : null;
    const flightRect = flightSource && source instanceof HTMLElement ? source.getBoundingClientRect()
      : addSource ? { left: addSource.left, top: addSource.top, width: addSource.width, height: addSource.height } : null;
    if (flightRect && bag instanceof HTMLElement) {
      const rect = bag.getBoundingClientRect();
      setCartFlight({
        image: product.image || imageFallback,
        destination: "cart",
        left: flightRect.left,
        top: flightRect.top,
        width: flightRect.width,
        height: flightRect.height,
        deltaX: rect.left + rect.width / 2 - (flightRect.left + flightRect.width / 2),
        deltaY: rect.top + rect.height / 2 - (flightRect.top + flightRect.height / 2),
      });
    }
    setModal(null);
    setSelectedProduct(null);
    setAddSource(null);
    notify(`${acceptedQuantity} × ${product.name} (${size}) added to your bag`);
    if (closeAfterAdd) closeRouteModal();
  };
  const changeQuantity = (id: string, size: PackSize, delta: number) => setCart((current) => {
    const line = current.find((item) => item.product.id === id && item.size === size);
    if (!line) return current;
    const inOtherLines = current.filter((item) => item.product.id === id && item.size !== size).reduce((total, item) => total + item.quantity, 0);
    const quantity = Math.min(line.quantity + delta, line.product.stock - inOtherLines);
    return current.map((item) => item.product.id === id && item.size === size ? { ...item, quantity } : item).filter((item) => item.quantity > 0);
  });
  const openAdmin = (target: Page) => {
    if (target === "shop") { navigateTo("/home"); return; }
    if (target === "tracking") { navigateTo("/track-order"); return; }
    navigateTo(target === "dashboard" ? "/crm" : `/crm/${target}`);
  };
  const goToSection = (section: string, focusSearch = false) => {
    const wait = mobileNavOpen ? 260 : 0;
    const path = section === "home" ? "/home" : section === "story" ? "/story" : "/products";
    navigateTo(path);
    window.setTimeout(() => {
      if (section === "story") {
        window.scrollTo({ top: 0, left: 0, behavior: "auto" });
      } else {
        scrollToSection(section, "smooth");
      }
      if (focusSearch) document.getElementById("product-search")?.focus({ preventScroll: true });
    }, wait);
  };
  const goToCategory = (item: string) => {
    setFiltersOpen(false);
    navigateTo(item === "All" ? "/products" : `/products/${slugify(item)}`);
  };
  const openTracking = (trackingNumber?: string) => {
    setOrderSearch(user?.email || "");
    setOrderIdSearch(trackingNumber?.trim() || "");
    navigateTo("/track-order");
  };
  const openContact = () => {
    setMobileNavOpen(false);
    navigateTo("/contact");
  };
  const openAccount = () => navigateTo(page === "shop" || page === "story" || page === "contact" || page === "cart" || page === "wishlist" || page === "tracking" ? "/account" : "/crm/login");
  const openCart = () => navigateTo("/cart");
  const openWishlist = () => navigateTo("/wishlist");
  const openCheckout = () => {
    setCheckoutShipping(null);
    setCheckoutQuote(null);
    navigateTo("/checkout");
  };
  const logout = async () => {
    let message = "You have been signed out.";
    try { await request("/auth/logout", { method: "POST" }); }
    catch (error) { message = `Signed out locally, but server logout failed: ${(error as Error).message}`; }
    localStorage.removeItem("northstar-token");
    setUser(null);
    navigateTo("/home");
    notify(message);
  };

  const saveProduct = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    const form = new FormData(event.currentTarget);
    const payload = Object.fromEntries(form.entries());
    try {
      if (editingProduct) await request<Product>(`/ShmProducts/${editingProduct.id}`, { method: "PUT", body: JSON.stringify(payload) });
      else await request<Product>("/ShmProducts", { method: "POST", body: JSON.stringify(payload) });
      await refresh();
      setModal(null);
      setEditingProduct(null);
      notify(editingProduct ? "Product updated" : "Product added to your collection");
    } catch (error) { notify((error as Error).message); }
  };

  const deleteProduct = async (product: Product) => {
    if (!window.confirm(`Remove "${product.name}" from the catalog?`)) return;
    try {
      await request(`/ShmProducts/${product.id}`, { method: "DELETE" });
      setProducts((current) => current.filter((item) => item.id !== product.id));
      notify("Product removed");
    } catch (error) { notify((error as Error).message); }
  };

  const updateOrder = async (order: Order, status: string) => {
    try {
      const updated = await request<Order>(`/orders/${order.id}`, { method: "PATCH", body: JSON.stringify({ status }) });
      setOrders((current) => current.map((item) => item.id === order.id ? updated : item));
      notify(`Order ${order.id} updated`);
    } catch (error) { notify((error as Error).message); }
  };

  const createShipment = async (order: Order) => {
    setShippingPendingId(order.id);
    try {
      const shipment = await request<Pick<Order, "shiprocketOrderId" | "shiprocketShipmentId" | "shiprocketChannelOrderId" | "shiprocketCourierCompanyId" | "shiprocketStatus" | "awbCode" | "trackingUrl" | "courierName" | "pickupRequested" | "trackingHistory">>(
        `/orders/${order.id}/shiprocket`,
        { method: "POST" },
      );
      setOrders((current) => current.map((item) => item.id === order.id ? { ...item, ...shipment } : item));
      notify(`Shipment created for ${order.id}; courier pickup ${shipment.pickupRequested ? "requested" : "needs attention"}.`);
    } catch (error) {
      notify((error as Error).message);
    } finally {
      setShippingPendingId(null);
    }
  };

  const trackOrders = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    try {
      const email = user?.email || orderSearch.trim();
      const identifier = orderIdSearch.trim();
      const found = await request<Order[]>(`/orders?email=${encodeURIComponent(email)}&id=${encodeURIComponent(identifier)}`);
      setOrderResults(found);
      if (!found.length) notify("No orders found for that email yet.");
      else if (identifier && found.length === 1) {
        const order = found[0];
        if (order.awbCode?.toLowerCase() === identifier.toLowerCase()) await refreshTracking(order);
        else if (order.returnRequest?.awbCode?.toLowerCase() === identifier.toLowerCase()) await refreshReturnTracking(order);
        else if (order.returnRequest?.replacementShipment?.awbCode?.toLowerCase() === identifier.toLowerCase()) await refreshExchangeTracking(order);
        else if (order.awbCode) await refreshTracking(order);
      }
    } catch (error) { notify((error as Error).message); }
  };

  const refreshTracking = async (order: Order) => {
    setTrackingPendingId(order.id);
    try {
      const email = user?.email || orderSearch.trim();
      const updated = await request<Order>(
        `/orders/${encodeURIComponent(order.id)}/tracking/refresh?email=${encodeURIComponent(email)}`,
        { method: "POST" },
      );
      setOrderResults((current) => current?.map((item) => item.id === order.id ? updated : item) || [updated]);
      notify(`Tracking refreshed for ${order.id}.`);
    } catch (error) {
      notify((error as Error).message);
    } finally {
      setTrackingPendingId(null);
    }
  };

  const refreshAdminTracking = async (order: Order) => {
    setTrackingPendingId(order.id);
    try {
      const updated = await request<Order>(
        `/orders/${encodeURIComponent(order.id)}/tracking/refresh?email=${encodeURIComponent(order.email)}`,
        { method: "POST" },
      );
      setOrders((current) => current.map((item) => item.id === order.id ? updated : item));
      notify(`Carrier tracking refreshed for ${order.id}.`);
    } catch (error) {
      notify((error as Error).message);
    } finally {
      setTrackingPendingId(null);
    }
  };

  const createReturnRequest = async (order: Order, reason: string) => {
    setReturnPendingId(order.id);
    try {
      const created = await request<ReturnRequest>(
        `/orders/${encodeURIComponent(order.id)}/return-request?email=${encodeURIComponent(user?.email || orderSearch.trim())}`,
        { method: "POST", body: JSON.stringify({ reason }) },
      );
      setOrderResults((current) => current?.map((item) => item.id === order.id ? { ...item, returnRequest: created } : item) || null);
      notify(`Return request submitted for ${order.id}.`);
    } catch (error) {
      notify((error as Error).message);
    } finally {
      setReturnPendingId(null);
    }
  };

  const refreshReturnTracking = async (order: Order) => {
    setReturnTrackingPendingId(order.id);
    try {
      const updated = await request<ReturnRequest>(
        `/orders/${encodeURIComponent(order.id)}/return-tracking/refresh?email=${encodeURIComponent(user?.email || orderSearch.trim())}`,
        { method: "POST" },
      );
      setOrderResults((current) => current?.map((item) => item.id === order.id ? { ...item, returnRequest: updated } : item) || null);
      notify(`Return tracking refreshed for ${order.id}.`);
    } catch (error) {
      notify((error as Error).message);
    } finally {
      setReturnTrackingPendingId(null);
    }
  };

  const refreshAdminReturnTracking = async (order: Order) => {
    setReturnTrackingPendingId(order.id);
    try {
      const updated = await request<ReturnRequest>(
        `/orders/${encodeURIComponent(order.id)}/return-tracking/refresh?email=${encodeURIComponent(order.email)}`,
        { method: "POST" },
      );
      setOrders((current) => current.map((item) => item.id === order.id ? { ...item, returnRequest: updated } : item));
      notify(`Return tracking refreshed for ${order.id}.`);
    } catch (error) {
      notify((error as Error).message);
    } finally {
      setReturnTrackingPendingId(null);
    }
  };

  const refreshAdminExchangeTracking = async (order: Order) => {
    setExchangeTrackingPendingId(order.id);
    try {
      const updated = await request<ReturnRequest>(
        `/orders/${encodeURIComponent(order.id)}/exchange-tracking/refresh?email=${encodeURIComponent(order.email)}`,
        { method: "POST" },
      );
      setOrders((current) => current.map((item) => item.id === order.id ? { ...item, returnRequest: updated } : item));
      notify(`Replacement tracking refreshed for ${order.id}.`);
    } catch (error) {
      notify((error as Error).message);
    } finally {
      setExchangeTrackingPendingId(null);
    }
  };

  const reviewReturn = async (
    order: Order,
    decision: "approve" | "reject",
    resolution?: "Refund" | "Exchange",
    rejectionReason?: string,
  ) => {
    setReturnReviewPendingId(order.id);
    try {
      const updated = await request<Order>(`/orders/${encodeURIComponent(order.id)}/return-request`, {
        method: "PATCH",
        body: JSON.stringify({ decision, resolution, rejectionReason }),
      });
      setOrders((current) => current.map((item) => item.id === order.id ? updated : item));
      notify(decision === "approve" ? `${resolution} approved for ${order.id}.` : `Return request rejected for ${order.id}.`);
    } catch (error) {
      notify((error as Error).message);
    } finally {
      setReturnReviewPendingId(null);
    }
  };

  const issueReturnRefund = async (order: Order) => {
    if (!window.confirm(`Issue a full refund for order ${order.id}?`)) return;
    setReturnReviewPendingId(order.id);
    try {
      const updated = await request<Order>(`/orders/${encodeURIComponent(order.id)}/return-request/refund`, { method: "POST" });
      setOrders((current) => current.map((item) => item.id === order.id ? updated : item));
      notify(`Refund submitted for ${order.id}.`);
    } catch (error) {
      notify((error as Error).message);
    } finally {
      setReturnReviewPendingId(null);
    }
  };

  const createExchangeShipment = async (order: Order) => {
    setReturnReviewPendingId(order.id);
    try {
      const updated = await request<Order>(`/orders/${encodeURIComponent(order.id)}/return-request/exchange-shipment`, { method: "POST" });
      setOrders((current) => current.map((item) => item.id === order.id ? updated : item));
      notify(`Replacement shipment created for ${order.id}.`);
    } catch (error) {
      notify((error as Error).message);
    } finally {
      setReturnReviewPendingId(null);
    }
  };

  const refreshExchangeTracking = async (order: Order) => {
    setExchangeTrackingPendingId(order.id);
    try {
      const updated = await request<ReturnRequest>(
        `/orders/${encodeURIComponent(order.id)}/exchange-tracking/refresh?email=${encodeURIComponent(user?.email || orderSearch.trim())}`,
        { method: "POST" },
      );
      setOrderResults((current) => current?.map((item) => item.id === order.id ? { ...item, returnRequest: updated } : item) || null);
      notify(`Replacement tracking refreshed for ${order.id}.`);
    } catch (error) {
      notify((error as Error).message);
    } finally {
      setExchangeTrackingPendingId(null);
    }
  };

  const getCheckoutQuote = (shipping: CheckoutDetails, couponCode = "") => request<CheckoutQuote>("/checkout/quote", {
    method: "POST",
    body: JSON.stringify({
      shipping,
      items: cart.map((line) => ({ productId: line.product.id, size: line.size, quantity: line.quantity })),
      ...(couponCode.trim() ? { couponCode: couponCode.trim() } : {}),
    }),
  });

  const checkout = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (!cart.length || checkoutBusy) return;
    const form = new FormData(event.currentTarget);
    const countryCode = String(form.get("countryCode") || "IN") as PhoneCountry["countryCode"];
    const selectedCountry = PHONE_COUNTRIES.find((country) => country.countryCode === countryCode) || PHONE_COUNTRIES[0];
    const rawPhone = String(form.get("phone") || "").trim();
    const parsedPhone = parsePhoneNumberFromString(rawPhone, countryCode);
    const phone = parsedPhone?.number ||
      (rawPhone.startsWith("+")
        ? rawPhone.replace(/[^\d+]/g, "")
        : `${String(form.get("callingCode") || selectedCountry.callingCode)}${rawPhone.replace(/\D/g, "").replace(/^0+/, "")}`);
    const shipping: CheckoutDetails = {
      firstName: String(form.get("firstName") || "").trim(),
      lastName: String(form.get("lastName") || "").trim(),
      email: String(form.get("email") || "").trim(),
      phone,
      address1: String(form.get("address1") || "").trim(),
      address2: String(form.get("address2") || "").trim(),
      landmark: String(form.get("landmark") || "").trim(),
      city: String(form.get("city") || "").trim(),
      state: String(form.get("state") || "").trim(),
      country: selectedCountry.name,
      pincode: String(form.get("pincode") || "").trim(),
    };
    setCheckoutBusy(true);
    try {
      setCheckoutShipping(shipping);
      setCheckoutQuote(await getCheckoutQuote(shipping));
    } catch (error) {
      notify((error as Error).message);
    } finally {
      setCheckoutBusy(false);
    }
  };

  const applyCheckoutCoupon = async (couponCode: string) => {
    if (!checkoutShipping || checkoutBusy) return;
    setCheckoutBusy(true);
    try {
      setCheckoutQuote(await getCheckoutQuote(checkoutShipping, couponCode));
      notify(couponCode.trim() ? "Coupon applied to your order." : "Coupon removed from your order.");
    } catch (error) {
      notify((error as Error).message);
    } finally {
      setCheckoutBusy(false);
    }
  };

  const finishPaidCheckout = (order: Order) => {
    setPendingPaymentVerification(null);
    setConfirmationOrder(order);
    setCart([]);
    setModal("payment-confirmation");
    setCheckoutShipping(null);
    setCheckoutQuote(null);
    setOrders((current) => [order, ...current.filter((item) => item.id !== order.id)]);
    setOrderSearch(order.email);
    setOrderResults([order]);
  };

  const closePaymentConfirmation = () => {
    setModal(null);
    setConfirmationOrder(null);
    navigateTo("/track-order");
    if (user?.role === "admin") refresh(user).catch((error: Error) => setToast(error.message));
  };

  const retryPaymentVerification = async () => {
    if (!pendingPaymentVerification || checkoutBusy) return;
    const pending = pendingPaymentVerification;
    setCheckoutBusy(true);
    try {
      const result = await request<PaymentVerificationResult>("/payments/razorpay/verify", {
        method: "POST",
        body: JSON.stringify(pending.proof),
      });
      if (result.paymentStatus === "Failed" && result.orderCreationStatus === "not_started") {
        setPendingPaymentVerification(null);
        notify(result.message);
      } else if (result.paymentStatus === "Failed") {
        setPendingPaymentVerification({ proof: pending.proof, result });
      } else if (result.paymentStatus === "Paid" && result.order) {
        finishPaidCheckout(result.order);
      } else {
        setPendingPaymentVerification({ proof: pending.proof, result });
      }
    } catch (error) {
      setPendingPaymentVerification({
        ...pending,
        result: {
          ...pending.result,
          message: "We could not confirm your payment yet. Please check again; do not pay a second time.",
        },
      });
      notify((error as Error).message);
    } finally {
      setCheckoutBusy(false);
    }
  };

  const payCheckout = async () => {
    if (!checkoutShipping || !checkoutQuote || checkoutBusy) return;
    if (!checkoutQuote.shippingOption) {
      notify("Confirm a serviceable delivery address before payment.");
      return;
    }
    const shipping = checkoutShipping;
    const shippingOption = checkoutQuote.shippingOption;
    const couponCode = checkoutQuote.pricing.couponCode;
    setCheckoutBusy(true);
    try {
      const checkoutOrder = await request<{
        keyId: string; razorpayOrderId: string; amount: number; currency: string; name: string; description: string;
        pricing: CheckoutQuote["pricing"];
        shippingOption: CheckoutQuote["shippingOption"];
      }>("/payments/razorpay/orders", {
        method: "POST",
        body: JSON.stringify({
          shipping,
          items: cart.map((line) => ({ productId: line.product.id, size: line.size, quantity: line.quantity })),
          expectedShippingCourierCompanyId: shippingOption.courierCompanyId,
          expectedShippingAmount: shippingOption.amount,
          expectedDeliveryFee: checkoutQuote.pricing.deliveryFee,
          ...(couponCode ? { couponCode } : {}),
        }),
      });
      setCheckoutQuote((current) => current ? {
        ...current,
        pricing: checkoutOrder.pricing,
        shippingOption: checkoutOrder.shippingOption,
      } : current);
      await loadRazorpay();
      if (!window.Razorpay) throw new Error("Razorpay checkout is unavailable. Please try again.");
      const verificationAttempt = await new Promise<PendingPaymentVerification>((resolve, reject) => {
        let finished = false;
        const fail = (error: Error) => {
          if (finished) return;
          finished = true;
          reject(error);
        };
        const razorpay = new window.Razorpay!({
          key: checkoutOrder.keyId,
          amount: checkoutOrder.amount,
          currency: checkoutOrder.currency,
          name: checkoutOrder.name,
          description: checkoutOrder.description,
          order_id: checkoutOrder.razorpayOrderId,
          prefill: {
            name: `${shipping.firstName} ${shipping.lastName}`.trim(),
            email: shipping.email,
            contact: shipping.phone,
          },
          theme: { color: "#354b39" },
          handler: async (payment) => {
            const proof = {
              razorpayOrderId: payment.razorpay_order_id,
              razorpayPaymentId: payment.razorpay_payment_id,
              razorpaySignature: payment.razorpay_signature,
            };
            try {
              const result = await request<PaymentVerificationResult>("/payments/razorpay/verify", {
                method: "POST",
                body: JSON.stringify(proof),
              });
              if (!finished) {
                finished = true;
                resolve({ proof, result });
              }
            } catch (error) {
              if (!finished) {
                finished = true;
                resolve({
                  proof,
                  result: {
                    paymentStatus: "Pending",
                    message: "We could not confirm your payment yet. Please check again; do not pay a second time.",
                    orderCreationStatus: "pending",
                  },
                });
              }
            }
          },
          modal: { ondismiss: () => fail(new Error("Checkout was closed before payment completed.")) },
        });
        razorpay.on("payment.failed", (payment) => {
          const paymentId = payment.error?.metadata?.payment_id;
          if (paymentId) {
            request<{ recorded: boolean }>("/payments/razorpay/failure", {
              method: "POST",
              body: JSON.stringify({
                razorpayOrderId: payment.error?.metadata?.order_id || checkoutOrder.razorpayOrderId,
                razorpayPaymentId: paymentId,
              }),
            }).then(() => user?.role === "admin" ? refresh(user) : undefined)
              .catch((error: Error) => setToast(`Payment failed, but its CRM status could not be recorded: ${error.message}`));
          }
          notify(payment.error?.description || "This payment attempt failed. You may try again or close checkout.");
        });
        razorpay.open();
      });
      if (verificationAttempt.result.paymentStatus === "Failed" &&
        verificationAttempt.result.orderCreationStatus === "not_started") {
        setPendingPaymentVerification(null);
        notify(verificationAttempt.result.message);
      } else if (verificationAttempt.result.paymentStatus === "Failed") {
        setPendingPaymentVerification(verificationAttempt);
      } else if (verificationAttempt.result.paymentStatus === "Paid" && verificationAttempt.result.order) {
        finishPaidCheckout(verificationAttempt.result.order);
      } else {
        setPendingPaymentVerification(verificationAttempt);
      }
    } catch (error) { notify((error as Error).message); }
    finally { setCheckoutBusy(false); }
  };

  const toggleFavorite = (productId: string, flightSource?: HTMLElement) => {
    const removing = favorites.includes(productId);
    if (!removing && flightSource) {
      const source = flightSource.closest(".product-card")?.querySelector(".product-image");
      const target = document.querySelector(".header-favorites");
      if (source instanceof HTMLElement && target instanceof HTMLElement) {
        const sourceRect = source.getBoundingClientRect();
        const targetRect = target.getBoundingClientRect();
        const product = products.find((item) => item.id === productId);
        setCartFlight({
          image: product?.image || imageFallback,
          destination: "wishlist",
          left: sourceRect.left,
          top: sourceRect.top,
          width: sourceRect.width,
          height: sourceRect.height,
          deltaX: targetRect.left + targetRect.width / 2 - (sourceRect.left + sourceRect.width / 2),
          deltaY: targetRect.top + targetRect.height / 2 - (sourceRect.top + sourceRect.height / 2),
        });
      }
    }
    setFavorites((current) =>
      removing ? current.filter((id) => id !== productId) : [...current, productId],
    );
    notify(removing ? "Removed from your wishlist." : "Added to your wishlist.");
  };

  const accountSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    const form = new FormData(event.currentTarget);
    const mode = String(form.get("mode"));
    const username = String(form.get("username") || "").trim();
    const password = String(form.get("password") || "");
    const confirmPassword = String(form.get("confirmPassword") || "");
    if (mode === "forgot") {
      try {
        await request("/auth/forgot-password", {
          method: "POST",
          body: JSON.stringify({ email: String(form.get("email") || "").trim() }),
        });
        notify("If an account exists for that email, a reset link is on its way.");
      } catch (error) { notify((error as Error).message); }
      return;
    }
    if (mode === "reset") {
      if (password !== confirmPassword) {
        notify("Passwords do not match.");
        return;
      }
      const token = new URLSearchParams(window.location.hash.slice(1)).get("resetToken") || "";
      try {
        const result = await request<{ message: string }>("/auth/reset-password", {
          method: "POST",
          body: JSON.stringify({ token, password, confirmPassword }),
        });
        closeRouteModal();
        notify(result.message);
      } catch (error) { notify((error as Error).message); }
      return;
    }
    const payload = mode === "signup" ? {
      firstName: String(form.get("firstName") || ""),
      lastName: String(form.get("lastName") || ""),
      email: String(form.get("email") || ""),
      phone: (() => {
        const rawPhone = String(form.get("phone") || "").trim();
        const phoneCountryCode = String(form.get("phoneRegion") || "IN") as PhoneCountry["countryCode"];
        const parsedPhone = parsePhoneNumberFromString(rawPhone, phoneCountryCode);
        return parsedPhone?.number ||
          (rawPhone.startsWith("+")
            ? rawPhone.replace(/[^\d+]/g, "")
            : `${String(form.get("countryCode") || "+91")}${rawPhone.replace(/\D/g, "").replace(/^0+/, "")}`);
      })(),
      password,
      confirmPassword,
    } : username ? {
      username,
      password,
    } : {
      email: String(form.get("email") || ""),
      password,
    };
    if (mode === "signup" && password !== confirmPassword) {
      notify("Passwords do not match.");
      return;
    }
    try {
      const result = await request<{ customer: User; token: string }>(mode === "signup" ? "/auth/register" : "/auth/login", {
        method: "POST", body: JSON.stringify(payload),
      });
      localStorage.setItem("northstar-token", result.token);
      setUser(result.customer);
      await refresh(result.customer);
      closeRouteModal();
      notify(`Welcome${result.customer.name ? `, ${result.customer.name.split(" ")[0]}` : ""}!`);
    } catch (error) { notify((error as Error).message); }
  };

  const updateAdminUsername = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    const username = String(new FormData(event.currentTarget).get("username") || "").trim();
    try {
      const customer = await request<User>("/auth/admin/username", {
        method: "PATCH",
        body: JSON.stringify({ username }),
      });
      setUser(customer);
      notify("CRM username updated. You can now sign in with it or your email.");
    } catch (error) { notify((error as Error).message); }
  };

  return (
    <>
      {page === "shop" || page === "story" || page === "contact" || page === "cart" || page === "wishlist" || page === "tracking" ? (
        <div className="storefront-topbar">
          {announcement.enabled && <AnnouncementBar config={announcement} />}
          <StoreHeader cart={cart} subtotal={subtotal} cartCount={cartCount} favoriteCount={favorites.length} cartFlying={cartFlight?.destination === "cart"} user={user} products={products} loading={loading} categories={categories.filter((item) => item !== "All")} onMenu={() => setMobileNavOpen(true)} onHome={() => goToSection("home")} onProducts={() => goToSection("collection")} onProduct={(product) => navigateTo(`/product/${slugify(product.name)}`)} onStory={() => goToSection("story")} onSearch={() => goToSection("collection", true)} onViewCart={openCart} onViewWishlist={openWishlist} onQuantity={changeQuantity} onCheckout={openCheckout} onAccount={openAccount} onContact={openContact} />
        </div>
      ) : (
        <AdminHeader onStore={() => openAdmin("shop")} user={user} onAccount={openAccount} />
      )}
      {mobileNavOpen && <MobileNavigation categories={categories.filter((item) => item !== "All")} products={products} loading={loading} onClose={() => setMobileNavOpen(false)} onHome={() => goToSection("home")} onProducts={() => goToSection("collection")} onCategory={goToCategory} onProduct={(product) => navigateTo(`/product/${slugify(product.name)}`)} onStory={() => goToSection("story")} onSearch={() => goToSection("collection", true)} onTrack={openTracking} onAccount={openAccount} onContact={openContact} />}
      {page === "shop" ? (
        <main className="storefront" id="home">
          {route.section === "home" && <StoreHero product={heroProduct} onProducts={() => goToSection("collection")} onStory={() => goToSection("story")} />}
          <section className="collection section-wrap" id="collection">
            <div className="section-heading">
              <div className="collection-tools">
                <div className="search-field"><Search size={16} /><input id="product-search" aria-label="Search products" title="Search products" placeholder="Find something lovely" value={query} onChange={(event) => setQuery(event.target.value)} /><kbd>Enter</kbd></div>
                <div className="collection-filter-anchor" ref={filterAnchorRef}>
                  <button type="button" className={`filter-button ${filtersActive ? "is-active" : ""}`} aria-label={filtersActive ? "Product filters applied" : "Product filters"} title={filtersActive ? "Product filters applied" : "Product filters"} aria-expanded={filtersOpen} aria-controls={filtersOpen ? "catalog-filter-panel" : undefined} onClick={() => setFiltersOpen((open) => !open)}><SlidersHorizontal size={17} /></button>
                  {filtersOpen && <div className="collection-filter-panel" id="catalog-filter-panel" role="region" aria-label="Product filters">
                    <div className="collection-filter-heading"><strong>Refine products</strong><span>{visibleProducts.length} results</span></div>
                    <div className="collection-filter-grid">
                      <label className="collection-filter-field">Category<select value={category} onChange={(event) => goToCategory(event.currentTarget.value)}>{categories.map((item) => <option key={item} value={item}>{item}</option>)}</select></label>
                      <label className="collection-filter-field">Availability<select value={availabilityFilter} onChange={(event) => setAvailabilityFilter(event.currentTarget.value as typeof availabilityFilter)}><option value="all">All products</option><option value="in-stock">In stock</option><option value="out-of-stock">Out of stock</option></select></label>
                      <label className="collection-filter-field">Starting price<select value={priceFilter} onChange={(event) => setPriceFilter(event.currentTarget.value as typeof priceFilter)}><option value="all">Any price</option><option value="under-100">Under ₹100</option><option value="100-200">₹100–₹200</option><option value="over-200">Over ₹200</option></select></label>
                      <label className="collection-filter-field collection-filter-sort">Sort by<select value={sortOrder} onChange={(event) => setSortOrder(event.currentTarget.value as typeof sortOrder)}><option value="featured">Featured</option><option value="price-low">Price: Low to high</option><option value="price-high">Price: High to low</option><option value="name">Name: A to Z</option></select></label>
                    </div>
                    <div className="collection-filter-footer"><span>{visibleProducts.length} products shown</span><button type="button" onClick={() => { setAvailabilityFilter("all"); setPriceFilter("all"); goToCategory("All"); }}>Reset filters</button></div>
                  </div>}
                </div>
              </div>
            </div>
            <div className="category-row">
              {categories.map((item) => <button key={item} className={`category-chip ${category === item ? "active" : ""}`} onClick={() => goToCategory(item)}>{item}</button>)}
              <label className="sort-link"><span>Sort:</span><select aria-label="Sort products" value={sortOrder} onChange={(event) => setSortOrder(event.currentTarget.value as typeof sortOrder)}><option value="featured">Featured</option><option value="price-low">Price: Low to high</option><option value="price-high">Price: High to low</option><option value="name">Name: A to Z</option></select></label>
            </div>
            {loading ? <div className="loading-state"><div className="spinner" /> Gathering the good stuff...</div> : (
              <div className="product-grid">
                {visibleProducts.map((product, index) => <ProductCard key={product.id} product={product} index={index} favorite={favorites.includes(product.id)} onFavorite={(source) => toggleFavorite(product.id, source)} onAdd={(source) => openProductOptions(product, source)} onOpen={(source) => openProductOptions(product, source)} />)}
                {!visibleProducts.length && <div className="empty-products">Nothing found just yet. Try another search.</div>}
              </div>
            )}
            <div className="collection-footer"><span>Good things take time. Here are {products.length} to start with.</span><button className="text-button" onClick={() => { setQuery(""); goToCategory("All"); }}>See everything <ArrowRight size={15} /></button></div>
          </section>

          <StoreFooter footerSettings={footerSettings} leftProduct={footerLeftProduct} rightProduct={footerRightProduct} onSubscribe={submitNewsletterRequest} onHome={() => goToSection("home")} onProducts={() => goToSection("collection")} onStory={() => goToSection("story")} />
        </main>
      ) : page === "story" ? (
        <main className="story-page">
          <OurStoryPage
            featuredProduct={heroProduct}
            leftProduct={footerLeftProduct}
            rightProduct={footerRightProduct}
            onShop={() => goToSection("collection")}
            onContact={openContact}
          />
          <StoreFooter footerSettings={footerSettings} leftProduct={footerLeftProduct} rightProduct={footerRightProduct} onSubscribe={submitNewsletterRequest} onHome={() => goToSection("home")} onProducts={() => goToSection("collection")} onStory={() => goToSection("story")} />
        </main>
      ) : page === "contact" ? (
        <main className="contact-page">
          <ContactPage
            onShop={() => goToSection("collection")}
            onHome={() => goToSection("home")}
          />
          <StoreFooter footerSettings={footerSettings} leftProduct={footerLeftProduct} rightProduct={footerRightProduct} onSubscribe={submitNewsletterRequest} onHome={() => goToSection("home")} onProducts={() => goToSection("collection")} onStory={() => goToSection("story")} />
        </main>
      ) : page === "cart" ? (
        <CartPage
          cart={cart}
          subtotal={subtotal}
          products={products}
          onQuantity={changeQuantity}
          onCheckout={openCheckout}
          onAdd={(product) => addToCart(product, "250g", 1, false)}
          onHome={() => goToSection("home")}
          onProducts={() => goToSection("collection")}
          footerSettings={footerSettings}
          footerLeftProduct={footerLeftProduct}
          footerRightProduct={footerRightProduct}
          onSubscribe={submitNewsletterRequest}
          onStory={() => goToSection("story")}
        />
      ) : page === "wishlist" ? (
        <WishlistPage
          products={wishlistProducts}
          loading={loading}
          onAdd={(product, size, source) => {
            addToCart(product, size, 1, false, source);
            setFavorites((current) => current.filter((id) => id !== product.id));
          }}
          onRemove={toggleFavorite}
          onProducts={() => goToSection("collection")}
          onHome={() => goToSection("home")}
          onStory={() => goToSection("story")}
          footerSettings={footerSettings}
          footerLeftProduct={footerLeftProduct}
          footerRightProduct={footerRightProduct}
          onSubscribe={submitNewsletterRequest}
        />
      ) : page === "tracking" ? null : (
        <AdminPanel page={page} user={user} products={products} orders={orders} customers={customers} paymentOverview={paymentOverview} productSearchAnalytics={productSearchAnalytics} searchAnalyticsLoading={searchAnalyticsLoading} announcement={announcement} footerSettings={footerSettings} shippingSettings={shippingSettings} onSaveAnnouncement={saveAnnouncement} onSaveFooterSettings={saveFooterSettings} onSaveShippingSettings={saveShippingSettings} onReviewReturn={reviewReturn} onIssueReturnRefund={issueReturnRefund} onCreateExchangeShipment={createExchangeShipment} onRefreshOrderTracking={refreshAdminTracking} onRefreshReturnTracking={refreshAdminReturnTracking} onRefreshExchangeTracking={refreshAdminExchangeTracking} trackingPendingId={trackingPendingId} returnTrackingPendingId={returnTrackingPendingId} exchangeTrackingPendingId={exchangeTrackingPendingId} returnReviewPendingId={returnReviewPendingId} onRefreshSearchAnalytics={refreshProductSearchAnalytics} onAccount={openAccount} onNavigate={openAdmin} onNewProduct={() => { setEditingProduct(null); setModal("product"); }} onEditProduct={(product) => { setEditingProduct(product); setModal("product"); }} onDeleteProduct={deleteProduct} onUpdateOrder={updateOrder} onShiprocket={createShipment} shippingPendingId={shippingPendingId} />
      )}
      {modal === "checkout" && <ModalShell
        className={pendingPaymentVerification ? "payment-status-modal" : "checkout-modal"}
        title={pendingPaymentVerification ? "Payment update." : "A good choice."}
        onClose={() => {
        if (checkoutBusy) return;
        if (!pendingPaymentVerification) {
          setCheckoutShipping(null);
          setCheckoutQuote(null);
        }
        closeRouteModal();
      }}>{pendingPaymentVerification
        ? <PaymentVerificationPanel
          pending={pendingPaymentVerification}
          busy={checkoutBusy}
          onCheckAgain={retryPaymentVerification}
        />
        : <CheckoutForm
        user={user}
        shipping={checkoutShipping}
        review={checkoutQuote}
        busy={checkoutBusy}
        onSubmit={checkout}
        onApplyCoupon={applyCheckoutCoupon}
        onBack={() => setCheckoutQuote(null)}
        onPay={payCheckout}
      />}</ModalShell>}
      {modal === "payment-confirmation" && confirmationOrder && <ModalShell
        className="payment-confirmation-modal"
        title="Order placed successfully."
        onClose={closePaymentConfirmation}
      >
        <PaymentConfirmation order={confirmationOrder} onTrack={closePaymentConfirmation} />
      </ModalShell>}
      {modal === "contact" && <ModalShell title="We’re here to help." onClose={() => setModal(null)}><ContactDetails /></ModalShell>}
      {modal === "account" && <ModalShell className="account-modal" title={user ? `Hello, ${user.name.split(" ")[0]}.` : page !== "shop" && page !== "tracking" ? "CRM sign in." : "Come on in."} onClose={closeRouteModal}><AccountForm user={user} onSubmit={accountSubmit} onUpdateUsername={updateAdminUsername} onLogout={logout} notify={notify} defaultMode={page === "shop" ? "signup" : "login"} crmMode={page !== "shop" && page !== "tracking"} /></ModalShell>}
      {modal === "product" && <ModalShell title={editingProduct ? "Make it yours." : "A new good thing."} onClose={() => { setModal(null); setEditingProduct(null); }} wide><ProductForm product={editingProduct} onSubmit={saveProduct} onCancel={() => { setModal(null); setEditingProduct(null); }} /></ModalShell>}
      {modal === "add-to-bag" && selectedProduct && <ModalShell title={selectedProduct.name} onClose={closeRouteModal}><ProductOptions product={selectedProduct} size={selectedSize} quantity={selectedQuantity} available={Math.max(0, selectedProduct.stock - cart.filter((line) => line.product.id === selectedProduct.id).reduce((total, line) => total + line.quantity, 0))} onSizeChange={setSelectedSize} onQuantityChange={setSelectedQuantity} onAdd={() => addToCart(selectedProduct, selectedSize, selectedQuantity)} /></ModalShell>}
      {cartFlight && <div className={`${cartFlight.destination === "wishlist" ? "wishlist-flight" : "bag-flight"}`} aria-hidden="true" onAnimationEnd={() => setCartFlight(null)} style={{ left: cartFlight.left, top: cartFlight.top, width: cartFlight.width, height: cartFlight.height, "--fly-x": `${cartFlight.deltaX}px`, "--fly-y": `${cartFlight.deltaY}px` } as CartFlightStyle}><img src={cartFlight.image} alt="" /></div>}
      {toast && <div className="toast"><span className="toast-check"><Check size={14} /></span>{toast}</div>}
      {isStorefrontPage && <button type="button" className="floating-track" aria-label="Track an order" data-tooltip="Track an order" onClick={() => openTracking()}><Package size={21} /></button>}
      {page === "tracking" && <div className="tracking-content"><button className="back-store" onClick={() => openAdmin("shop")}><ChevronLeft size={15} /> Back to the store</button><div className="tracking-card"><span className="eyebrow"><span className="eyebrow-line" /> GOOD THINGS ARE ON THEIR WAY</span><h2>Track your <em>order.</em></h2><p>Sign in to see your orders, or use your confirmation email and order number, Shiprocket ID, or AWB to look up a guest order.</p><form className="tracking-form" onSubmit={trackOrders}><input required type="email" placeholder="you@example.com" value={user?.email || orderSearch} onChange={(event) => setOrderSearch(event.target.value)} disabled={Boolean(user)} /><input required={!user} placeholder="Order number, Shiprocket ID, or AWB" value={orderIdSearch} onChange={(event) => setOrderIdSearch(event.target.value)} /><button className="button button-dark">Find my order <ArrowRight size={15} /></button></form>{orderResults && <OrderList orders={orderResults} compact returnPolicy={returnPolicy} onRequestReturn={createReturnRequest} returnPendingId={returnPendingId} onRefreshTracking={refreshTracking} trackingPendingId={trackingPendingId} onRefreshReturnTracking={refreshReturnTracking} returnTrackingPendingId={returnTrackingPendingId} onRefreshExchangeTracking={refreshExchangeTracking} exchangeTrackingPendingId={exchangeTrackingPendingId} />}</div></div>}
      {isStorefrontPage && <SupportChat user={user} />}
    </>
  );
}

function AnnouncementBar({ config }: { config: AnnouncementConfig }) {
  const items = config.items.filter((item) => item.text.trim() || item.image);
  if (!items.length) return null;
  const announcementIcons = [Leaf, Truck, ShieldCheck, Heart];
  const renderItem = (item: AnnouncementItem, index: number, duplicate = false) => {
    const Icon = announcementIcons[index % announcementIcons.length];
    const content = <>
      <Icon className="announcement-icon" size={22} strokeWidth={1.8} />
      {item.image && <img src={item.image} alt="" />}
      {item.text && <span>{item.text}</span>}
    </>;
    return <span className={`announcement-item announcement-item-${index + 1}`} key={`${item.id}-${duplicate ? "duplicate" : "original"}`} aria-hidden={duplicate || undefined}>
      {item.link ? <a href={item.link} target={item.link.startsWith("http") ? "_blank" : undefined} rel={item.link.startsWith("http") ? "noreferrer" : undefined}>{content}</a> : content}
    </span>;
  };
  return <div className="announcement" style={{
    height: config.height,
    background: config.backgroundColor,
    color: config.textColor,
    fontSize: config.fontSize,
  }}>
    <div className="announcement-track" style={{ animationDuration: `${config.speedSeconds}s` }}>
      <div className="announcement-track-sequence">{items.map((item, index) => renderItem(item, index))}</div>
      <div className="announcement-track-sequence" aria-hidden="true">{items.map((item, index) => renderItem(item, index, true))}</div>
    </div>
  </div>;
}

function FooterSettingsManager({ settings, onSave }: { settings: StorefrontFooterSettings; onSave: (settings: StorefrontFooterSettings) => Promise<void> }) {
  const [draft, setDraft] = useState<StorefrontFooterSettings>(settings);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState("");

  useEffect(() => setDraft(settings), [settings]);

  const updateLink = (id: string, patch: Partial<StorefrontFooterSettings["socialLinks"][number]>) => {
    setDraft((current) => ({
      ...current,
      socialLinks: current.socialLinks.map((link) => link.id === id ? { ...link, ...patch } : link),
    }));
  };
  const addLink = () => setDraft((current) => ({
    ...current,
    socialLinks: [...current.socialLinks, { id: `social-${crypto.randomUUID()}`, platform: "Instagram", url: "" }],
  }));
  const removeLink = (id: string) => setDraft((current) => ({
    ...current,
    socialLinks: current.socialLinks.filter((link) => link.id !== id),
  }));
  const submit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    setSaving(true);
    setError("");
    try {
      await onSave(draft);
    } catch (saveError) {
      setError(saveError instanceof Error ? saveError.message : "Could not save footer settings.");
    } finally {
      setSaving(false);
    }
  };

  return <form className="announcement-manager footer-settings-manager" onSubmit={submit}>
    <section className="admin-card announcement-settings">
      <div className="card-heading"><div><h2>Newsletter contact</h2><p>Customer requests open an email draft to this address.</p></div></div>
      <label className="footer-settings-email">Contact email<input type="email" value={draft.newsletterEmail} onChange={(event) => setDraft((current) => ({ ...current, newsletterEmail: event.target.value }))} placeholder="news@sirihomemades.com" /></label>
      <p className="footer-settings-note">This is an email-request fallback, not an automated mailing-list subscription. Choose a newsletter provider to enable direct subscriptions.</p>
    </section>
    <section className="admin-card announcement-items">
      <div className="card-heading"><div><h2>Social profiles</h2><p>Add, edit, or remove the links shown in the storefront footer. Up to 12 profiles.</p></div><button type="button" className="outline-button" onClick={addLink} disabled={draft.socialLinks.length >= 12}><Plus size={14} /> Add profile</button></div>
      <div className="announcement-item-list">
        {draft.socialLinks.map((link) => <div className="footer-social-editor" key={link.id}>
          <label>Platform<select value={link.platform} onChange={(event) => updateLink(link.id, { platform: event.target.value })}>
            {["Facebook", "Instagram", "YouTube", "Pinterest", "WhatsApp", "TikTok", "Other"].map((platform) => <option key={platform} value={platform}>{platform}</option>)}
          </select></label>
          <label>Profile URL<input type="url" required pattern="https://.+" value={link.url} onChange={(event) => updateLink(link.id, { url: event.target.value })} placeholder="https://..." /></label>
          <button type="button" className="announcement-remove" aria-label={`Remove ${link.platform} profile`} title={`Remove ${link.platform} profile`} onClick={() => removeLink(link.id)}><X size={15} /></button>
        </div>)}
        {!draft.socialLinks.length && <div className="quiet-empty"><Share2 size={18} /> Add a social profile link to show it in the footer.</div>}
      </div>
    </section>
    {error && <p className="announcement-error">{error}</p>}
    <div className="announcement-manager-actions"><button type="submit" className="button button-dark" disabled={saving}>{saving ? "Saving…" : "Save footer settings"} <Check size={14} /></button></div>
  </form>;
}

function ShippingSettingsManager({ settings, onSave }: { settings: StoreShippingSettings; onSave: (settings: StoreShippingSettings) => Promise<void> }) {
  const [draft, setDraft] = useState<StoreShippingSettings>(settings);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState("");

  useEffect(() => setDraft(settings), [settings]);

  const update = (patch: Partial<StoreShippingSettings>) =>
    setDraft((current) => ({ ...current, ...patch }));
  const submit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    setSaving(true);
    setError("");
    try {
      await onSave(draft);
    } catch (saveError) {
      setError(saveError instanceof Error ? saveError.message : "Could not save shipping settings.");
    } finally {
      setSaving(false);
    }
  };

  return <form className="shipping-settings-manager" onSubmit={submit}>
    <section className="admin-card shipping-settings-card">
      <div className="card-heading"><div><h2>Parcel dimensions</h2><p>Used for serviceability checks, lowest-price courier rates, and shipment creation.</p></div></div>
      <div className="shipping-pickup-pin"><MapPin size={14} /><span>Pickup PIN</span><strong>{draft.pickupPincode || "560015"}</strong><small>7th Cross Road, Kammagondahalli, Jalahalli West, Bengaluru</small></div>
      <div className="shipping-dimensions">
        <label>Length (cm)<input type="number" min="0.1" max="200" step="0.1" required value={draft.packageLengthCm || ""} onChange={(event) => update({ packageLengthCm: Number(event.target.value) })} /></label>
        <label>Breadth (cm)<input type="number" min="0.1" max="200" step="0.1" required value={draft.packageBreadthCm || ""} onChange={(event) => update({ packageBreadthCm: Number(event.target.value) })} /></label>
        <label>Height (cm)<input type="number" min="0.1" max="200" step="0.1" required value={draft.packageHeightCm || ""} onChange={(event) => update({ packageHeightCm: Number(event.target.value) })} /></label>
      </div>
      <p className="shipping-settings-note">Enter the outer packed parcel size. Checkout rates cannot be confirmed until all three dimensions are saved.</p>
    </section>
    <section className="admin-card shipping-settings-card">
      <div className="card-heading"><div><h2>Customer returns</h2><p>Delivered orders are eligible during the configured window. Customers can request a return from order tracking.</p></div></div>
      <label className="shipping-return-toggle"><input type="checkbox" checked={draft.customerReturnsEnabled} onChange={(event) => update({ customerReturnsEnabled: event.target.checked })} /><span><strong>Enable customer return requests</strong><small>Requests are checked against delivery date and return-window settings.</small></span></label>
      <label className="shipping-return-window">Return window (days)<input type="number" min="1" max="90" step="1" required value={draft.returnWindowDays} onChange={(event) => update({ returnWindowDays: Number(event.target.value) })} /><small>Choose between 1 and 90 days from delivery.</small></label>
    </section>
    {error && <p className="announcement-error">{error}</p>}
    <div className="announcement-manager-actions"><button type="submit" className="button button-dark" disabled={saving}>{saving ? "Saving…" : "Save shipping settings"} <Check size={14} /></button></div>
  </form>;
}

function AnnouncementManager({ config, onSave }: { config: AnnouncementConfig; onSave: (config: AnnouncementConfig) => Promise<void> }) {
  const [draft, setDraft] = useState<AnnouncementConfig>(config);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState("");

  useEffect(() => setDraft(config), [config]);

  const updateItem = (id: string, patch: Partial<AnnouncementItem>) => {
    setDraft((current) => ({ ...current, items: current.items.map((item) => item.id === id ? { ...item, ...patch } : item) }));
  };
  const addItem = () => setDraft((current) => ({
    ...current,
    items: [...current.items, { id: `announcement-${Date.now()}`, text: "", image: "", link: "" }],
  }));
  const removeItem = (id: string) => setDraft((current) => ({ ...current, items: current.items.filter((item) => item.id !== id) }));
  const submit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    setSaving(true);
    setError("");
    try {
      await onSave(draft);
    } catch (saveError) {
      setError((saveError as Error).message);
    } finally {
      setSaving(false);
    }
  };
  const loadImage = (id: string, file?: File) => {
    if (!file) return;
    if (!file.type.startsWith("image/")) { setError("Choose an image file."); return; }
    if (file.size > 5 * 1024 * 1024) { setError("Images must be smaller than 5 MB."); return; }
    setError("");
    const reader = new FileReader();
    reader.onload = () => updateItem(id, { image: String(reader.result) });
    reader.readAsDataURL(file);
  };

  return <form className="announcement-manager" onSubmit={submit}>
    <section className="admin-card announcement-settings">
      <div className="card-heading"><div><h2>Bar settings</h2><p>Colors, size, and looping speed.</p></div><label className="toggle-label"><input type="checkbox" checked={draft.enabled} onChange={(event) => setDraft((current) => ({ ...current, enabled: event.target.checked }))} /><span>Enabled</span></label></div>
      <div className="announcement-settings-grid">
        <label>Background<input type="color" value={draft.backgroundColor} onChange={(event) => setDraft((current) => ({ ...current, backgroundColor: event.target.value }))} /></label>
        <label>Text color<input type="color" value={draft.textColor} onChange={(event) => setDraft((current) => ({ ...current, textColor: event.target.value }))} /></label>
        <label>Bar height (px)<input type="number" min={24} max={120} value={draft.height} onChange={(event) => setDraft((current) => ({ ...current, height: Math.max(24, Math.min(120, Number(event.target.value) || 24)) }))} /></label>
        <label>Text size (px)<input type="number" min={8} max={30} value={draft.fontSize} onChange={(event) => setDraft((current) => ({ ...current, fontSize: Math.max(8, Math.min(30, Number(event.target.value) || 8)) }))} /></label>
        <label>Scroll speed (seconds)<input type="number" min={8} max={120} value={draft.speedSeconds} onChange={(event) => setDraft((current) => ({ ...current, speedSeconds: Math.max(8, Math.min(120, Number(event.target.value) || 8)) }))} /></label>
      </div>
      <div className="announcement-preview" style={{ height: draft.height, background: draft.backgroundColor, color: draft.textColor, fontSize: draft.fontSize }}>
        <div>{draft.items[0]?.image && <img src={draft.items[0].image} alt="" />}<span>{draft.items[0]?.text || "Announcement preview"}</span></div>
      </div>
    </section>
    <section className="admin-card announcement-items">
      <div className="card-heading"><div><h2>Announcement items</h2><p>Add text, links, and images. Items scroll in sequence.</p></div><button type="button" className="outline-button" onClick={addItem}><Plus size={14} /> Add item</button></div>
      <div className="announcement-item-list">
        {draft.items.map((item, index) => <div className="announcement-item-editor" key={item.id}>
          <div className="announcement-item-number">0{index + 1}</div>
          <div className="announcement-item-fields">
            <label>Text<textarea rows={2} value={item.text} onChange={(event) => updateItem(item.id, { text: event.target.value })} placeholder="Your announcement message" /></label>
            <div className="announcement-item-row">
              <label>Link <span className="optional">(optional)</span><input value={item.link} onChange={(event) => updateItem(item.id, { link: event.target.value })} placeholder="/products or https://" /></label>
              <label>Image <span className="optional">(optional)</span><input type="file" accept="image/*" onChange={(event) => loadImage(item.id, event.target.files?.[0])} /></label>
            </div>
          </div>
          {item.image && <img className="announcement-item-image" src={item.image} alt="Announcement preview" />}
          <button type="button" className="announcement-remove" aria-label="Remove announcement item" title="Remove announcement item" onClick={() => removeItem(item.id)}><X size={15} /></button>
        </div>)}
        {!draft.items.length && <div className="quiet-empty"><Sparkles size={18} /> Add an announcement item to start.</div>}
      </div>
    </section>
    {error && <p className="announcement-error">{error}</p>}
    <div className="announcement-manager-actions"><button type="submit" className="button button-dark" disabled={saving}>{saving ? "Saving…" : "Save announcement"} <Check size={14} /></button></div>
  </form>;
}

function MiniCartPanel({ id, cart, subtotal, onQuantity, onClose, onViewCart, onCheckout, onProducts }: {
  id: string;
  cart: CartLine[];
  subtotal: number;
  onQuantity: (id: string, size: PackSize, delta: number) => void;
  onClose: () => void;
  onViewCart: () => void;
  onCheckout: () => void;
  onProducts: () => void;
}) {
  const itemCount = cart.reduce((total, line) => total + line.quantity, 0);
  return <section className="mini-cart-panel" id={id} role="dialog" aria-label="Your shopping bag">
    <div className="mini-cart-heading">
      <div><span className="eyebrow"><span className="eyebrow-line" /> YOUR LITTLE BAG</span><strong>{itemCount} {itemCount === 1 ? "item" : "items"} in your bag</strong></div>
      <button className="mini-cart-close" aria-label="Close shopping bag" title="Close shopping bag" onClick={onClose}><X size={16} /></button>
    </div>
    {cart.length ? <>
      <div className="mini-cart-items">
        {cart.map(({ product, size, quantity }) => <article className="mini-cart-item" key={`${product.id}-${size}`}>
          <img src={product.image || imageFallback} alt="" />
          <div className="mini-cart-item-info">
            <span>{product.category} · {size}</span>
            <strong>{product.name}</strong>
            <div className="mini-cart-item-bottom">
              <div className="quantity-control mini-cart-quantity">
                <button aria-label={`Decrease ${product.name} quantity`} title={`Decrease ${product.name} quantity`} onClick={() => onQuantity(product.id, size, -1)}><Minus size={11} /></button>
                <span>{quantity}</span>
                <button aria-label={`Increase ${product.name} quantity`} title={`Increase ${product.name} quantity`} onClick={() => onQuantity(product.id, size, 1)}><Plus size={11} /></button>
              </div>
              <b>{money(packPrice(product, size) * quantity)}</b>
            </div>
          </div>
          <button className="mini-cart-remove" aria-label={`Remove ${product.name}`} title={`Remove ${product.name}`} onClick={() => onQuantity(product.id, size, -quantity)}><X size={13} /></button>
        </article>)}
      </div>
      <div className="mini-cart-summary">
        <div><span>Subtotal</span><strong>{money(subtotal)}</strong></div>
        <small>{subtotal >= FREE_SHIPPING_THRESHOLD ? "Complimentary shipping unlocked" : `Add ${money(FREE_SHIPPING_THRESHOLD - subtotal)} for complimentary shipping`}</small>
        <button className="button button-dark mini-cart-checkout" onClick={onCheckout}>Checkout <ArrowRight size={14} /></button>
        <button className="mini-cart-view" onClick={onViewCart}>View full cart <ArrowRight size={13} /></button>
        <span className="mini-cart-secure"><ShieldCheck size={12} /> Secure checkout</span>
      </div>
    </> : <div className="mini-cart-empty">
      <span><ShoppingBag size={21} /></span><strong>Your bag is taking a little break.</strong>
      <button onClick={onProducts}>Explore the collection <ArrowRight size={13} /></button>
    </div>}
  </section>;
}

function StoreHero({ product, onProducts, onStory }: { product: Product | null; onProducts: () => void; onStory: () => void }) {
  return <section className="store-hero" aria-labelledby="store-hero-title">
    <div className="store-hero-copy">
      <span className="store-hero-kicker"><Heart size={16} /> A Warm Welcome from Siri’s Home Mades</span>
      <h1 id="store-hero-title">From Our Home to <em>Your Heart.</em></h1>
      <p className="store-hero-tagline">Pure <span>·</span> Homemade <span>·</span> With Love</p>
      <div className="store-hero-facts" aria-label="Our values">
        <span><Leaf size={21} /> 100% Natural</span><i />
        <span><Home size={21} /> Homemade Goodness</span><i />
        <span><ShieldCheck size={21} /> Safe &amp; Healthy</span><i />
        <span><Heart size={21} /> Loved by Many</span>
      </div>
      <div className="store-hero-actions">
        <button className="store-hero-primary" onClick={onProducts}>Explore Our Products <ArrowRight size={17} /></button>
        <button className="store-hero-secondary" onClick={onStory}>Know More <ArrowRight size={16} /></button>
      </div>
    </div>
    <div className="store-hero-media" aria-label={product ? `Featured ${product.name}` : "Homemade products"}>
      <div className="store-hero-image-frame">
        {product?.image
          ? <img key={product.id} src={product.image} alt={product.name} />
          : <div className="store-hero-fallback"><BrandLogo /></div>}
      </div>
      <span className="store-hero-heart" aria-hidden="true"><Heart size={34} /><Heart size={22} /></span>
    </div>
  </section>;
}

function StoreHeader({ cart, subtotal, cartCount, favoriteCount, cartFlying, user, products, loading, categories, onMenu, onHome, onProducts, onProduct, onStory, onSearch, onViewCart, onViewWishlist, onQuantity, onCheckout, onAccount, onContact }: {
  cart: CartLine[];
  subtotal: number;
  cartCount: number;
  favoriteCount: number;
  cartFlying: boolean;
  user: User | null;
  products: Product[];
  loading: boolean;
  categories: string[];
  onMenu: () => void;
  onHome: () => void;
  onProducts: () => void;
  onProduct: (product: Product) => void;
  onStory: () => void;
  onSearch: () => void;
  onViewCart: () => void;
  onViewWishlist: () => void;
  onQuantity: (id: string, size: PackSize, delta: number) => void;
  onCheckout: () => void;
  onAccount: () => void;
  onContact: () => void;
}) {
  const [productsOpen, setProductsOpen] = useState(false);
  const [activeCategory, setActiveCategory] = useState<string | null>(null);
  const [cartOpen, setCartOpen] = useState(false);
  const productsTriggerRef = useRef<HTMLButtonElement>(null);
  const cartAnchorRef = useRef<HTMLDivElement>(null);
  const categoryProducts = activeCategory ? products.filter((product) => product.category === activeCategory) : [];
  const closeProductsMenu = () => { setProductsOpen(false); setActiveCategory(null); };
  useEffect(() => {
    if (!cartOpen) return;
    const handlePointerDown = (event: PointerEvent) => {
      if (!(event.target instanceof Node) || !cartAnchorRef.current?.contains(event.target)) setCartOpen(false);
    };
    const handleCartKey = (event: KeyboardEvent) => {
      if (event.key === "Escape") setCartOpen(false);
    };
    document.addEventListener("pointerdown", handlePointerDown);
    document.addEventListener("keydown", handleCartKey);
    return () => {
      document.removeEventListener("pointerdown", handlePointerDown);
      document.removeEventListener("keydown", handleCartKey);
    };
  }, [cartOpen]);
  return <header className="store-header">
    <button className="mobile-menu" aria-label="Open shopping menu" title="Open shopping menu" onClick={onMenu}><Menu size={19} /><span>Menu</span></button>
    <nav className="header-side header-nav" aria-label="Main navigation">
      <button className="home-nav-link" onClick={onHome}><Home size={17} />Home</button>
      <div className="products-nav" onMouseLeave={closeProductsMenu} onBlur={(event) => { if (!event.currentTarget.contains(event.relatedTarget as Node | null)) closeProductsMenu(); }} onKeyDown={(event) => {
        if (event.key !== "Escape") return;
        event.preventDefault();
        event.stopPropagation();
        closeProductsMenu();
        productsTriggerRef.current?.focus();
      }}>
        <button ref={productsTriggerRef} className={productsOpen ? "open" : ""} aria-expanded={productsOpen} aria-controls="products-menu" onMouseEnter={() => setProductsOpen(true)} onClick={() => { if (productsOpen) closeProductsMenu(); else { setActiveCategory(null); setProductsOpen(true); } }}><LayoutGrid size={18} />Our Products <ChevronDown size={13} /></button>
        {productsOpen && <div className={`products-menu ${activeCategory ? "has-active-category" : ""}`} id="products-menu">
          <div className="products-menu-heading"><span className="products-menu-title">{activeCategory ? `SHOP ${activeCategory.toUpperCase()}` : "SHOP BY CATEGORY"}</span><button className="products-menu-all" onClick={() => { closeProductsMenu(); onProducts(); }}>All products <ArrowRight size={13} /></button></div>
          <div className="products-menu-content" aria-live="polite">
            <div className="products-menu-categories" role="group" aria-label="Product categories">
              {categories.map((item) => <button type="button" key={item} className={activeCategory === item ? "active" : ""} onMouseEnter={() => setActiveCategory(item)} onFocus={() => setActiveCategory(item)} onClick={() => setActiveCategory(item)}>
                <span><b>{item}</b><small>{products.filter((product) => product.category === item).length} products</small></span><ChevronRight size={13} />
              </button>)}
            </div>
            {activeCategory && <div className="products-menu-items" key={activeCategory}>
              <div className="products-menu-list-heading"><strong>{activeCategory}</strong><span>{categoryProducts.length} {categoryProducts.length === 1 ? "item" : "items"}</span></div>
              {categoryProducts.length ? categoryProducts.map((product) => <button type="button" className="products-menu-item" key={product.id} onClick={() => { closeProductsMenu(); onProduct(product); }}>
                <span><b>{product.name}</b><small>From {money(product.price)}</small></span>
                <ArrowUpRight size={13} />
              </button>) : <span className="products-menu-empty">{loading ? "Loading products…" : "No products in this category yet."}</span>}
            </div>}
          </div>
        </div>}
      </div>
      <button onClick={onStory}><BookOpen size={18} />About Us</button>
      <button onClick={onContact}><Mail size={18} />Contact Us</button>
    </nav>
    <button className="wordmark" onClick={onHome} aria-label="Siri’s Home Mades home" title="Go to home"><BrandLogo variant="dark" className="store-brand-logo" markSrc="/siris-home-mades-logo.png" /></button>
    <button className="header-search-inline" onClick={onSearch} aria-label="Search products" title="Search products"><Search size={17} /><span>Find something lovely...</span></button>
    <div className="header-side header-actions">
      <button className="account-button" aria-label="My account" title="My account" onClick={onAccount}><UserRound size={20} /><span className="account-label">{user ? user.name.split(" ")[0] : "Account"}</span><ChevronDown size={14} /></button>
      <button type="button" className="header-favorites" aria-label={`View wishlist, ${favoriteCount} ${favoriteCount === 1 ? "item" : "items"}`} title="View wishlist" onClick={onViewWishlist}>
        <Heart size={20} aria-hidden="true" />
        <span className="header-favorites-count" aria-hidden="true">{favoriteCount}</span>
      </button>
      <span className="header-action-divider" aria-hidden="true" />
      <div className="cart-popover-anchor" ref={cartAnchorRef}>
        <button className={`bag-button ${cartFlying ? "bag-pulse" : ""}`} aria-label={`Shopping bag, ${cartCount} items`} title={`Shopping bag, ${cartCount} items`} aria-expanded={cartOpen} aria-controls="header-cart-panel" aria-haspopup="dialog" onClick={() => setCartOpen((open) => !open)}><ShoppingBag size={21} /><span className="bag-count">{cartCount}</span><span className="bag-label">My Cart</span><ChevronDown size={14} /></button>
        {cartOpen && <MiniCartPanel id="header-cart-panel" cart={cart} subtotal={subtotal} onQuantity={onQuantity} onClose={() => setCartOpen(false)} onViewCart={() => { setCartOpen(false); onViewCart(); }} onCheckout={() => { setCartOpen(false); onCheckout(); }} onProducts={() => { setCartOpen(false); onProducts(); }} />}
      </div>
    </div>
  </header>;
}

function AdminHeader({ onStore, user, onAccount }: { onStore: () => void; user: User | null; onAccount: () => void }) {
  return <header className="admin-topbar"><button className="admin-logo" onClick={onStore} title="Open storefront"><BrandLogo className="admin-brand-logo" /><span className="studio-badge">CRM</span></button><div className="admin-top-actions"><span className="live-status"><span /> Store is live</span><button className="icon-button" aria-label="Help" title="Help"><CircleHelp size={18} /></button><button className="avatar-button" onClick={onAccount} title="Account settings">{user?.name?.slice(0, 1).toUpperCase() || "A"}</button></div></header>;
}

function MobileNavigation({ categories, products, loading, onClose, onHome, onProducts, onCategory, onProduct, onStory, onSearch, onTrack, onAccount, onContact }: { categories: string[]; products: Product[]; loading: boolean; onClose: () => void; onHome: () => void; onProducts: () => void; onCategory: (category: string) => void; onProduct: (product: Product) => void; onStory: () => void; onSearch: () => void; onTrack: () => void; onAccount: () => void; onContact: () => void }) {
  const [categoriesOpen, setCategoriesOpen] = useState(false);
  const [activeCategory, setActiveCategory] = useState<string | null>(null);
  const productsToggleRef = useRef<HTMLButtonElement>(null);
  const firstCategoryRef = useRef<HTMLButtonElement>(null);
  const mobileBackRef = useRef<HTMLButtonElement>(null);
  const categoryProducts = activeCategory ? products.filter((product) => product.category === activeCategory) : [];
  const toggleCategories = () => { setActiveCategory(null); setCategoriesOpen((open) => !open); };
  useEffect(() => {
    if (!categoriesOpen) return;
    if (activeCategory) mobileBackRef.current?.focus();
    else firstCategoryRef.current?.focus();
  }, [categoriesOpen, activeCategory]);
  return <div className="mobile-nav-overlay" onMouseDown={(event) => { if (event.target === event.currentTarget) onClose(); }}>
    <nav className="mobile-nav-panel" aria-label="Shopping menu" onKeyDown={(event) => {
      if (event.key !== "Escape") return;
      event.preventDefault();
      event.stopPropagation();
      if (activeCategory) setActiveCategory(null);
      else if (categoriesOpen) { setCategoriesOpen(false); productsToggleRef.current?.focus(); }
      else onClose();
    }}>
      <div className="mobile-nav-top"><span className="wordmark"><BrandLogo className="mobile-brand-logo" /></span><button className="close-button" onClick={onClose} aria-label="Close menu" title="Close menu"><X size={19} /></button></div>
      <span className="mobile-nav-eyebrow">TRADITIONAL FOODS · MADE WITH CARE</span>
      <button onClick={onHome}><span>01</span> Home <ArrowRight size={16} /></button>
      <button ref={productsToggleRef} aria-expanded={categoriesOpen} aria-controls="mobile-products-menu" onClick={toggleCategories}><span>02</span> Products <ChevronDown className={categoriesOpen ? "rotated" : ""} size={16} /></button>
      {categoriesOpen && <div className="mobile-products-menu">
        {activeCategory ? <div className="mobile-item-list">
          <button ref={mobileBackRef} type="button" className="mobile-back-categories" onClick={() => { setActiveCategory(null); firstCategoryRef.current?.focus(); }}><ChevronLeft size={13} /> All categories</button>
          <button className="mobile-view-category" onClick={() => { onClose(); onCategory(activeCategory); }}>{activeCategory} · View all</button>
          {categoryProducts.length ? categoryProducts.map((product) => <button type="button" key={product.id} onClick={() => { onClose(); onProduct(product); }}><span>{product.name}</span><small>From {money(product.price)}</small></button>) : <span>{loading ? "Loading products…" : "No products in this category yet."}</span>}
        </div> : <div className="mobile-category-list">
          <button ref={firstCategoryRef} onClick={() => { onClose(); onProducts(); }}>All products<ArrowRight size={13} /></button>
          {categories.map((item) => <button type="button" key={item} onClick={() => setActiveCategory(item)}>
            <span><b>{item}</b><small>{products.filter((product) => product.category === item).length} products</small></span><ChevronRight size={13} />
          </button>)}
        </div>}
      </div>}
      <button onClick={onStory}><span>03</span> Our story <ArrowRight size={16} /></button>
      <button onClick={onSearch}><span><Search size={15} /></span> Search the collection <ArrowRight size={16} /></button>
      <div className="mobile-nav-secondary"><button onClick={onTrack}><Package size={15} /> Track an order</button><button onClick={onAccount}><UserRound size={15} /> My account</button><button onClick={onContact}><PhoneCall size={15} /> Contact</button></div>
      <p>Traditional sweets and pickles, made with care.</p>
    </nav>
  </div>;
}

function OurStoryPage({ featuredProduct, leftProduct, rightProduct, onShop, onContact }: {
  featuredProduct: Product | null;
  leftProduct: Product | null;
  rightProduct: Product | null;
  onShop: () => void;
  onContact: () => void;
}) {
  const featuredImage = featuredProduct?.image || leftProduct?.image || rightProduct?.image || imageFallback;

  return (
    <div className="story-content">
      <section className="story-hero">
        <div className="story-hero-leaf story-hero-leaf-one" aria-hidden="true"><Leaf size={54} /></div>
        <div className="story-hero-leaf story-hero-leaf-two" aria-hidden="true"><Leaf size={36} /></div>
        <div className="story-hero-copy">
          <span className="story-kicker"><Heart size={14} /> Our story</span>
          <h1>Made at home.<br /><em>Shared with love.</em></h1>
          <p>At Siri’s Home Mades, every recipe begins with familiar flavours, patient hands and the warmth of an Indian kitchen.</p>
          <button className="story-primary-button" onClick={onShop}>Explore our flavours <ArrowRight size={16} /></button>
        </div>
        <div className="story-hero-media">
          <div className="story-hero-ring" />
          <img src={featuredImage} alt="Traditional treats made with care" />
          <span className="story-handmade-note"><Heart size={13} /> Small-batch & handmade</span>
        </div>
      </section>

      <section className="story-intro">
        <div className="story-section-label"><span>01</span><i /><strong>Our beginning</strong></div>
        <div className="story-intro-grid">
          <div>
            <h2>A kitchen story,<br /><em>passed forward.</em></h2>
          </div>
          <div className="story-intro-copy">
            <p>What started as treasured family recipes became a simple wish: to make honest, delicious sweets and pickles feel close to home, wherever they are enjoyed.</p>
            <p>We prepare in considered batches, choose ingredients with care and keep the character of homemade food at the heart of every jar and box.</p>
          </div>
        </div>
      </section>

      <section className="story-feature" aria-labelledby="story-feature-title">
        <div className="story-feature-image">
          <img src={leftProduct?.image || featuredImage} alt="A homemade favourite from Siri’s kitchen" />
          <span><Heart size={14} fill="currentColor" /> A favourite from our family table</span>
        </div>
        <div className="story-feature-copy">
          <div className="story-section-label"><span>02</span><i /><strong>The story that stayed</strong></div>
          <blockquote id="story-feature-title">“The best recipes were never written down. They were remembered by heart.”</blockquote>
          <p>Our story began with preparing a little extra for loved ones—one tray of sweets, one jar of pickle, and the quiet joy of sending them home with a full heart.</p>
          <p>That feeling still guides Siri’s Home Mades today. Each batch is made slowly, packed thoughtfully, and shared with the same care as food passed across a family table.</p>
        </div>
      </section>

      <section className="story-values">
        <article>
          <span><Leaf size={22} /></span>
          <small>01 · Ingredients</small>
          <h3>Chosen with care</h3>
          <p>Fresh ingredients and time-honoured recipes guide everything we make.</p>
        </article>
        <article>
          <span><Heart size={22} /></span>
          <small>02 · Craft</small>
          <h3>Made in small batches</h3>
          <p>Careful preparation keeps every sweet and pickle consistently homemade.</p>
        </article>
        <article>
          <span><Users size={22} /></span>
          <small>03 · Together</small>
          <h3>Made for sharing</h3>
          <p>Our favourites are meant for festivals, conversations and everyday joy.</p>
        </article>
      </section>

      <section className="story-process">
        <div className="story-process-heading">
          <span className="eyebrow"><span className="eyebrow-line" /> FROM OUR HOME TO YOURS</span>
          <h2>How every order <em>comes together.</em></h2>
        </div>
        <div className="story-process-track">
          <article><span>01</span><div><h3>We prepare</h3><p>Each batch is made with patience and care.</p></div></article>
          <article><span>02</span><div><h3>We pack</h3><p>Freshness is protected in thoughtful packaging.</p></div></article>
          <article><span>03</span><div><h3>We deliver</h3><p>Your favourites begin their journey to your door.</p></div></article>
        </div>
      </section>

      <section className="story-cta">
        <div className="story-cta-copy">
          <span><Sparkles size={14} /> Taste the tradition</span>
          <h2>Good food feels like home.</h2>
          <p>Come find a familiar favourite or discover a new one.</p>
        </div>
        <div className="story-cta-actions">
          <button className="story-primary-button" onClick={onShop}>Shop the collection <ArrowRight size={16} /></button>
          <button className="story-secondary-button" onClick={onContact}><Mail size={15} /> Talk to us</button>
        </div>
      </section>
    </div>
  );
}

function ContactPage({ onShop, onHome }: { onShop: () => void; onHome: () => void }) {
  const submitContact = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (!PUBLIC_SUPPORT_EMAIL) return;
    const form = new FormData(event.currentTarget);
    const firstName = String(form.get("firstName") || "").trim();
    const phone = String(form.get("phone") || "").trim();
    const email = String(form.get("email") || "").trim();
    const message = String(form.get("message") || "").trim();
    const subject = encodeURIComponent(`Website enquiry from ${firstName}`);
    const body = encodeURIComponent(`Name: ${firstName}\nEmail: ${email}\nPhone: ${phone}\n\n${message}`);
    window.location.href = `mailto:${PUBLIC_SUPPORT_EMAIL}?subject=${subject}&body=${body}`;
  };

  return (
    <div className="contact-content">
      <section className="contact-hero">
        <span className="contact-kicker"><MessageCircle size={15} /> Contact us</span>
        <h1>Let’s stay <em>connected.</em></h1>
        <p>Have a question, a special request or an order to discuss? Our team would love to hear from you.</p>
      </section>
      <section className="contact-layout">
        <div className="contact-details-panel">
          <div className="contact-details-heading">
            <span><Mail size={18} /></span>
            <div><small>Reach us directly</small><h2>We’re here to help.</h2></div>
          </div>
          <div className="contact-detail-list">
            {PUBLIC_SUPPORT_EMAIL && <a href={`mailto:${PUBLIC_SUPPORT_EMAIL}`}><span><Mail size={18} /></span><div><small>Email</small><strong>{PUBLIC_SUPPORT_EMAIL}</strong></div><ArrowUpRight size={15} /></a>}
            {PUBLIC_WHATSAPP_NUMBER && <a href={whatsAppLink(PUBLIC_WHATSAPP_NUMBER, "Hello, I need help with an order.")} target="_blank" rel="noreferrer"><span><MessageCircle size={18} /></span><div><small>WhatsApp</small><strong>Message our team</strong></div><ArrowUpRight size={15} /></a>}
            <div className="contact-address"><span><MapPin size={18} /></span><div><small>Visit or write to us</small><strong>7th Cross Road Kammagondahalli,<br />Jalahalli West, Bengaluru 560015</strong></div></div>
          </div>
          <button className="contact-shop-link" onClick={onShop}>Browse the collection <ArrowRight size={15} /></button>
        </div>
        <form className="contact-form" onSubmit={submitContact}>
          <span className="contact-form-kicker">Send a message</span>
          <h2>How can we help?</h2>
          <div className="contact-form-row">
            <label>First name<input name="firstName" required placeholder="Your name" /></label>
            <label>Phone number<input name="phone" type="tel" placeholder="+91" /></label>
          </div>
          <label>Email address<input name="email" type="email" required placeholder="you@example.com" /></label>
          <label>Message<textarea name="message" required rows={5} placeholder="Tell us what you need..." /></label>
          <button className="story-primary-button" type="submit" disabled={!PUBLIC_SUPPORT_EMAIL}>Send email <Send size={15} /></button>
          {!PUBLIC_SUPPORT_EMAIL && <p className="contact-form-note">Email support is not configured yet.</p>}
        </form>
      </section>
      <button className="contact-back-home" onClick={onHome}><ChevronLeft size={15} /> Back to home</button>
    </div>
  );
}

function FooterSocialIcon({ platform }: { platform: string }) {
  switch (platform.toLowerCase()) {
    case "facebook": return <span className="footer-social-letter footer-facebook-mark">f</span>;
    case "instagram": return <Instagram size={20} strokeWidth={2.2} />;
    case "youtube": return <Youtube size={21} strokeWidth={2.2} />;
    case "whatsapp": return <span className="footer-whatsapp-mark"><MessageCircle size={20} strokeWidth={2.2} /><PhoneCall size={9} strokeWidth={2.5} /></span>;
    default: return <Share2 size={19} strokeWidth={2.2} />;
  }
}

function StoreFooter({ footerSettings, leftProduct, rightProduct, onSubscribe, onHome, onProducts, onStory }: {
  footerSettings: StorefrontFooterSettings;
  leftProduct: Product | null;
  rightProduct: Product | null;
  onSubscribe: (event: FormEvent<HTMLFormElement>) => void;
  onHome: () => void;
  onProducts: () => void;
  onStory: () => void;
}) {
  const newsletterRecipient = footerSettings.newsletterEmail.trim() || PUBLIC_SUPPORT_EMAIL;
  const socialPlatforms = ["Facebook", "Instagram", "YouTube", "WhatsApp"];
  const socialLinks = socialPlatforms.map((platform) =>
    footerSettings.socialLinks.find((link) => link.platform.toLowerCase() === platform.toLowerCase()) ||
    { id: `unconfigured-${platform.toLowerCase()}`, platform, url: "" },
  );

  return <>
    <section className="footer-quote" id="story">
      {leftProduct && <div className="footer-quote-food footer-quote-left" aria-hidden="true"><img key={leftProduct.id} src={leftProduct.image} alt="" /></div>}
      <div className="footer-quote-copy">
        <span className="footer-quote-mark"><i /><Heart size={30} /><i /></span>
        <blockquote>“Familiar flavours, made for sharing.”</blockquote>
        <p>Good Food <b>·</b> Good Mood <b>·</b> Always with Siri’s Home Mades</p>
        <span className="footer-quote-underline" />
      </div>
      {rightProduct && <div className="footer-quote-food footer-quote-right" aria-hidden="true"><img key={rightProduct.id} src={rightProduct.image} alt="" /></div>}
    </section>
    <footer className="store-footer" id="store-footer">
      <div className="footer-main-grid">
        <section className="footer-brand-block">
          <button className="footer-brand-home" onClick={onHome} aria-label="Siri’s Home Mades home" title="Go to home"><BrandLogo variant="light" className="footer-brand-logo" /></button>
        </section>
        <nav className="footer-link-column" aria-label="Quick links">
          <h2><Home size={24} /> Quick Links</h2>
          <button onClick={onHome}><ChevronRight size={20} /> Home</button>
          <button onClick={onProducts}><ChevronRight size={20} /> Products</button>
          <button onClick={onStory}><ChevronRight size={20} /> Our Story</button>
        </nav>
        <section className="footer-connect">
          <h2><span className="footer-whatsapp-mark"><MessageCircle size={34} /><PhoneCall size={14} /></span> Stay Connected</h2>
          <p>Get the latest updates, offers and recipes.</p>
          <form className="footer-signup-form" onSubmit={onSubscribe}>
            <div className="footer-signup-field">
              <Mail size={25} aria-hidden="true" />
              <input type="tel" name="mobileNumber" required placeholder="Enter your mobile number" aria-label="Mobile number for updates" title="Enter your mobile number" />
              <button type="submit" disabled={!newsletterRecipient}>Subscribe <ArrowRight size={17} /></button>
            </div>
          </form>
        </section>
        <section className="footer-social-panel" aria-label="Social profiles">
          <h2><UserRound size={40} /> Follow Us</h2>
          <div className="footer-social-links" aria-label="Social profiles">
            {socialLinks.map((link) => {
              const icon = <span className={`footer-social-icon footer-social-${slugify(link.platform)}`}><FooterSocialIcon platform={link.platform} /></span>;
              const href = link.url || (link.platform === "WhatsApp" && PUBLIC_WHATSAPP_NUMBER
                ? whatsAppLink(PUBLIC_WHATSAPP_NUMBER, "Hello, I need help with an order.")
                : "");
              return href
                ? <a key={link.id} href={href} target="_blank" rel="noreferrer" aria-label={`${link.platform} profile`}>{icon}</a>
                : <span key={link.id} className="footer-social-unconfigured" aria-label={`${link.platform} profile is not configured`}>{icon}</span>;
            })}
          </div>
        </section>
      </div>
      <div className="footer-bottom">
        <span className="footer-address"><MapPin size={34} /> 7th Cross Road Kammagondahalli, Jalahalli West, Bengaluru, Karnataka 560015</span>
        <span className="footer-copyright">© {new Date().getFullYear()} Siri’s Home Mades. All rights reserved.</span>
      </div>
    </footer>
  </>;
}

function ProductCard({ product, index, favorite, onFavorite, onAdd, onOpen }: { product: Product; index: number; favorite: boolean; onFavorite: (source: HTMLElement) => void; onAdd: (source: HTMLElement) => void; onOpen: (source: HTMLElement) => void }) {
  return <article className="product-card" style={{ animationDelay: `${index * 70}ms` }}>
    <div className="product-visual">
      <button type="button" className="product-image" onClick={(event) => onOpen(event.currentTarget)} aria-label={`Choose a pack size for ${product.name}`}>
        <img src={product.image || imageFallback} alt={product.name} loading="lazy" onError={(event) => { event.currentTarget.src = imageFallback; }} />
        {product.badge && <span className="product-badge">{product.badge}</span>}
        <span className="quick-add"><Plus size={15} /> Choose pack size</span>
      </button>
      <button type="button" className={`wishlist ${favorite ? "is-favorite" : ""}`} aria-label={favorite ? `Remove ${product.name} from favorites` : `Add ${product.name} to favorites`} title={favorite ? `Remove ${product.name} from favorites` : `Add ${product.name} to favorites`} aria-pressed={favorite} onClick={(event) => onFavorite(event.currentTarget)}>
        <Heart size={16} fill={favorite ? "currentColor" : "none"} />
      </button>
    </div>
    <div className="product-meta"><div><span className="product-category">{product.category}</span><h3>{product.name}</h3></div><div className="product-price"><span>From {money(product.price)}</span><small>250g · {money(product.price)} / 500g · {money(product.price500)}</small>{product.compareAt && <del>{money(product.compareAt)}</del>}</div></div>
    <div className="product-bottom"><span className="rating"><Star size={12} fill="currentColor" /> {product.rating.toFixed(1)} <span>({product.stock + 8})</span></span><button className="add-link" onClick={(event) => onAdd(event.currentTarget)}>Choose size <ArrowUpRight size={13} /></button></div>
  </article>;
}

function AdminPanel({ page, user, products, orders, customers, paymentOverview, productSearchAnalytics, searchAnalyticsLoading, announcement, footerSettings, shippingSettings, onSaveAnnouncement, onSaveFooterSettings, onSaveShippingSettings, onReviewReturn, onIssueReturnRefund, onCreateExchangeShipment, onRefreshOrderTracking, onRefreshReturnTracking, onRefreshExchangeTracking, trackingPendingId, returnTrackingPendingId, exchangeTrackingPendingId, returnReviewPendingId, onRefreshSearchAnalytics, onAccount, onNavigate, onNewProduct, onEditProduct, onDeleteProduct, onUpdateOrder, onShiprocket, shippingPendingId }: { page: Page; user: User | null; products: Product[]; orders: Order[]; customers: Customer[]; paymentOverview: PaymentOverview | null; productSearchAnalytics: ProductSearchAnalytics | null; searchAnalyticsLoading: boolean; announcement: AnnouncementConfig; footerSettings: StorefrontFooterSettings; shippingSettings: StoreShippingSettings; onSaveAnnouncement: (config: AnnouncementConfig) => Promise<void>; onSaveFooterSettings: (settings: StorefrontFooterSettings) => Promise<void>; onSaveShippingSettings: (settings: StoreShippingSettings) => Promise<void>; onReviewReturn: (order: Order, decision: "approve" | "reject", resolution?: "Refund" | "Exchange", rejectionReason?: string) => void; onIssueReturnRefund: (order: Order) => void; onCreateExchangeShipment: (order: Order) => void; onRefreshOrderTracking: (order: Order) => void; onRefreshReturnTracking: (order: Order) => void; onRefreshExchangeTracking: (order: Order) => void; trackingPendingId: string | null; returnTrackingPendingId: string | null; exchangeTrackingPendingId: string | null; returnReviewPendingId: string | null; onRefreshSearchAnalytics: () => void; onAccount: () => void; onNavigate: (page: Page) => void; onNewProduct: () => void; onEditProduct: (product: Product) => void; onDeleteProduct: (product: Product) => void; onUpdateOrder: (order: Order, status: string) => void; onShiprocket: (order: Order) => void; shippingPendingId: string | null }) {
  const isAdmin = user?.role === "admin";
  const revenue = orders.filter((order) => order.status !== "Cancelled").reduce((total, order) => total + order.total, 0);
  const nav = [{ id: "dashboard" as const, label: "Overview", icon: LayoutDashboard }, { id: "orders" as const, label: "Orders", icon: Package, count: orders.filter((order) => order.status === "Processing").length }, { id: "products" as const, label: "Products", icon: Box }, { id: "customers" as const, label: "Customers", icon: Users }, { id: "announcement" as const, label: "Announcement", icon: Sparkles }, { id: "footer" as const, label: "Footer & socials", icon: Share2 }, { id: "shipping" as const, label: "Shipping & returns", icon: Truck }];
  const title = page === "dashboard" ? "Good morning, CRM." : page === "announcement" ? "Announcement bar" : page === "footer" ? "Footer & socials" : page === "shipping" ? "Shipping & returns" : page[0].toUpperCase() + page.slice(1);
  return <div className="admin-layout">
    <aside className="admin-sidebar">
      <div className="sidebar-store"><BrandLogo variant="light" className="sidebar-brand-logo" /><ChevronDown size={14} /></div>
      <div className="sidebar-label">WORKSPACE</div>
      <nav>{nav.map(({ id, label, icon: Icon, count }) => <button key={id} onClick={() => onNavigate(id)} className={`sidebar-link ${page === id ? "selected" : ""}`}><Icon size={17} />{label}{count ? <span className="sidebar-count">{count}</span> : null}</button>)}</nav>
      <div className="sidebar-bottom"><button className="sidebar-link"><Settings size={17} /> Settings</button><div className="sidebar-help"><div className="help-orb"><CircleHelp size={17} /></div><strong>Need a hand?</strong><p>We’re here to help you make it happen.</p><button>Visit our help center <ArrowUpRight size={12} /></button></div><div className="sidebar-profile"><div className="profile-pic">{user?.name?.slice(0, 1).toUpperCase() || "A"}</div><span><strong>{user?.name || "CRM Admin"}</strong><small>{user?.email || "Store administrator"}</small></span><ChevronDown size={14} /></div></div>
    </aside>
    <main className="admin-main"><div className="admin-page-heading"><div><div className="breadcrumb">Workspace <ChevronRight size={12} /> <span>{page === "dashboard" ? "Overview" : title}</span></div><h1>{title}</h1><p>{page === "dashboard" ? "Here’s what’s happening with your store today." : page === "products" ? "Create, update, and curate your collection." : page === "orders" ? "Keep every delivery moving in the right direction." : page === "customers" ? "Get to know the people behind every order." : page === "announcement" ? "Manage the scrolling message above the storefront header." : page === "footer" ? "Update your footer signup contact and social profile links." : page === "shipping" ? "Set parcel dimensions and your customer return policy." : "Your store at a glance."}</p></div>{isAdmin && <div className="heading-actions"><button className="outline-button"><ArrowDown size={15} /> Export</button>{page === "products" && <button className="button button-dark" onClick={onNewProduct}><Plus size={16} /> Add product</button>}{page === "dashboard" && <button className="button button-dark" onClick={onNewProduct}><Plus size={16} /> Add product</button>}</div>}</div>
      {isAdmin ? <>
        {page === "dashboard" && <Dashboard products={products} orders={orders} customers={customers} paymentOverview={paymentOverview} productSearchAnalytics={productSearchAnalytics} searchAnalyticsLoading={searchAnalyticsLoading} onRefreshSearchAnalytics={onRefreshSearchAnalytics} revenue={revenue} onNavigate={onNavigate} onUpdateOrder={onUpdateOrder} onShiprocket={onShiprocket} shippingPendingId={shippingPendingId} onNewProduct={onNewProduct} onEditProduct={onEditProduct} onDeleteProduct={onDeleteProduct} />}
        {page === "products" && <ProductManager products={products} onNew={onNewProduct} onEdit={onEditProduct} onDelete={onDeleteProduct} />}
        {page === "orders" && <OrderList orders={orders} onUpdate={onUpdateOrder} onShiprocket={onShiprocket} shippingPendingId={shippingPendingId} onAdminRefreshTracking={onRefreshOrderTracking} trackingPendingId={trackingPendingId} onAdminRefreshReturnTracking={onRefreshReturnTracking} returnTrackingPendingId={returnTrackingPendingId} onAdminRefreshExchangeTracking={onRefreshExchangeTracking} exchangeTrackingPendingId={exchangeTrackingPendingId} onReviewReturn={onReviewReturn} onIssueReturnRefund={onIssueReturnRefund} onCreateExchangeShipment={onCreateExchangeShipment} returnReviewPendingId={returnReviewPendingId} />}
        {page === "customers" && <CustomerList customers={customers} orders={orders} />}
        {page === "announcement" && <AnnouncementManager config={announcement} onSave={onSaveAnnouncement} />}
        {page === "footer" && <FooterSettingsManager settings={footerSettings} onSave={onSaveFooterSettings} />}
        {page === "shipping" && <ShippingSettingsManager settings={shippingSettings} onSave={onSaveShippingSettings} />}
      </> : <div className="admin-access-card"><span className="access-shield"><ShieldCheck size={23} /></span><h2>CRM access is protected.</h2><p>{user ? "This account doesn’t have store administrator access." : "Sign in with a CRM administrator account created through the API setup endpoint."}</p><button className="button button-dark" onClick={onAccount}>{user ? "Switch account" : "Sign in to CRM"} <ArrowRight size={15} /></button></div>}
    </main></div>;
}

function Dashboard({ products, orders, customers, paymentOverview, productSearchAnalytics, searchAnalyticsLoading, onRefreshSearchAnalytics, revenue, onNavigate, onUpdateOrder, onShiprocket, shippingPendingId, onNewProduct, onEditProduct, onDeleteProduct }: { products: Product[]; orders: Order[]; customers: Customer[]; paymentOverview: PaymentOverview | null; productSearchAnalytics: ProductSearchAnalytics | null; searchAnalyticsLoading: boolean; onRefreshSearchAnalytics: () => void; revenue: number; onNavigate: (page: Page) => void; onUpdateOrder: (order: Order, status: string) => void; onShiprocket: (order: Order) => void; shippingPendingId: string | null; onNewProduct: () => void; onEditProduct: (product: Product) => void; onDeleteProduct: (product: Product) => void }) {
  const pendingOrders = orders.filter((order) => order.status !== "Delivered" && order.status !== "Cancelled");
  const unitsSold = new Map<string, number>();
  const productRevenue = new Map<string, number>();
  orders.filter((order) => order.status !== "Cancelled").forEach((order) => order.items.forEach((item) => {
    unitsSold.set(item.productId, (unitsSold.get(item.productId) || 0) + item.quantity);
    productRevenue.set(item.productId, (productRevenue.get(item.productId) || 0) + item.price * item.quantity);
  }));
  const totalUnitsSold = [...unitsSold.values()].reduce((total, quantity) => total + quantity, 0);
  const featuredProducts = [...products].sort((a, b) => (unitsSold.get(b.id) || 0) - (unitsSold.get(a.id) || 0)).slice(0, 4);
  const stats = [
    { label: "Total sales", value: money(revenue), change: "All-time order revenue", icon: CreditCard, color: "mint", target: "orders", actionLabel: "View sales history" },
    { label: "Orders", value: String(orders.length).padStart(2, "0"), change: `${pendingOrders.length} to fulfill`, icon: ShoppingBag, color: "lavender", target: "orders", actionLabel: "View order history" },
    { label: "Customers", value: String(customers.length).padStart(2, "0"), change: "Registered accounts", icon: Users, color: "peach", target: "customers", actionLabel: "View customer history" },
    { label: "Products", value: String(products.length).padStart(2, "0"), change: `${products.filter((product) => product.stock < 10).length} low on stock`, icon: Box, color: "blue", target: "products", actionLabel: "View product catalog" },
    { label: "Items sold", value: String(totalUnitsSold), change: `${unitsSold.size} products with sales`, icon: ShoppingBag, color: "mint", target: "orders", actionLabel: "View sales orders" },
  ] as const;
  return <>
    <section className="stat-grid">{stats.map(({ label, value, change, icon: Icon, color, target, actionLabel }) => <button type="button" className={`stat-card stat-${color}`} key={label} onClick={() => onNavigate(target)} title={actionLabel} aria-label={`${label}: ${value}. ${actionLabel}.`}><div className="stat-top"><span>{label}</span><span className={`stat-icon ${color}`}><Icon size={16} /></span></div><strong>{value}</strong><small><span className="positive-dot" />{change}</small><span className="stat-card-action">{actionLabel}<ArrowRight size={11} /></span></button>)}</section>
    <div className="dashboard-grid">
      <section className="admin-card sales-card">
        <div className="card-heading"><div><h2>Sales overview</h2><p>Order revenue over the last 30 days.</p></div><span className="select-button">Last 30 days <ChevronDown size={13} /></span></div>
        <div className="sales-total">{money(revenue)} <span>{orders.length} orders</span></div>
        <SalesChart orders={orders} />
      </section>
      <section className="admin-card fulfillment-card">
        <div className="card-heading"><div><h2>Fulfillment</h2><p>Orders ready for a little love.</p></div><button className="text-button" onClick={() => onNavigate("orders")}>All orders <ArrowRight size={13} /></button></div>
        {pendingOrders.slice(0, 4).map((order) => <div className="fulfill-row" key={order.id}><div className="order-thumb">{order.items[0]?.image && <img src={order.items[0].image} alt="" />}</div><span><strong>{order.customer}</strong><small>{order.id} · {new Date(order.createdAt).toLocaleDateString()}</small></span><select aria-label={`Update status for ${order.id}`} value={order.status} onChange={(event) => onUpdateOrder(order, event.target.value)}><option>Processing</option><option>Packed</option><option>Shipped</option><option>Delivered</option></select></div>)}
        {pendingOrders.length === 0 && <div className="quiet-empty"><Package size={20} /><span>No orders need fulfillment right now.</span></div>}
      </section>
      <section className="admin-card top-products">
        <div className="card-heading"><div><h2>Sales by product</h2><p>Units sold and revenue, excluding cancelled orders.</p></div><button className="text-button" onClick={() => onNavigate("orders")}>View orders <ArrowRight size={13} /></button></div>
        {featuredProducts.map((product, index) => <div className="best-seller" key={product.id}><span className="product-rank">0{index + 1}</span><div className="best-thumb"><img src={product.image} alt="" /></div><span className="best-info"><strong>{product.name}</strong><small>{product.category} · {unitsSold.get(product.id) || 0} units sold</small></span><strong>{money(productRevenue.get(product.id) || 0)}</strong></div>)}
        {!featuredProducts.length && <div className="quiet-empty"><Package size={20} /><span>No products are available yet.</span></div>}
      </section>
      <section className="admin-card welcome-card"><div className="welcome-illustration"><div className="sun-disc" /><span className="plant-stem">✳</span><span className="welcome-sparkle">✧</span></div><span className="eyebrow">A THOUGHT FOR TODAY</span><h3>Small steps make<br />beautiful things.</h3><p>Your store is growing. Keep doing what you love — the rest follows.</p><button className="text-button">A little inspiration <ArrowRight size={13} /></button></section>
    </div>
    <PaymentStatusOverview overview={paymentOverview} />
    <ProductSearchOverview overview={productSearchAnalytics} refreshing={searchAnalyticsLoading} onRefresh={onRefreshSearchAnalytics} />
    <div className="dashboard-data">
      <section className="dashboard-data-block">
        <div className="dashboard-data-heading"><div><span className="eyebrow"><span className="eyebrow-line" /> ALL STORE ORDERS</span><h2>Orders</h2><p>{orders.length} total orders, including status and shipping details.</p></div><button className="text-button" onClick={() => onNavigate("orders")}>Open orders <ArrowRight size={13} /></button></div>
        <OrderList orders={orders} onUpdate={onUpdateOrder} onShiprocket={onShiprocket} shippingPendingId={shippingPendingId} />
      </section>
      <section className="dashboard-data-block">
        <div className="dashboard-data-heading"><div><span className="eyebrow"><span className="eyebrow-line" /> FULL CATALOG</span><h2>Products</h2><p>{products.length} products with inventory, pricing, and categories.</p></div><button className="text-button" onClick={() => onNavigate("products")}>Open products <ArrowRight size={13} /></button></div>
        <ProductManager products={products} onNew={onNewProduct} onEdit={onEditProduct} onDelete={onDeleteProduct} />
      </section>
      <section className="dashboard-data-block">
        <div className="dashboard-data-heading"><div><span className="eyebrow"><span className="eyebrow-line" /> CUSTOMER DIRECTORY</span><h2>Customers</h2><p>{customers.length} registered customer accounts and order totals.</p></div><button className="text-button" onClick={() => onNavigate("customers")}>Open customers <ArrowRight size={13} /></button></div>
        <CustomerList customers={customers} orders={orders} />
      </section>
    </div>
  </>;
}

function PaymentStatusOverview({ overview }: { overview: PaymentOverview | null }) {
  const statuses = [
    { label: "Passed", detail: "Successfully captured", count: overview?.counts.paid, tone: "paid" },
    { label: "Failed", detail: "Failed payment attempts", count: overview?.counts.failed, tone: "failed" },
    { label: "Pending", detail: "Checkout sessions awaiting payment", count: overview?.counts.pending, tone: "pending" },
    { label: "Refunded", detail: "Refunded checkouts", count: overview?.counts.refunded, tone: "refunded" },
  ];
  return <section className="admin-card payment-overview">
    <div className="card-heading"><div><h2>Payments overview</h2><p>Successful sessions, failed attempts, pending checkouts, and refunds.</p></div><CreditCard size={17} /></div>
    {overview ? <>
      <div className="payment-status-grid">{statuses.map(({ label, detail, count, tone }) => <div className={`payment-status payment-${tone}`} key={label}><span>{label}</span><strong>{count}</strong><small>{detail}</small></div>)}</div>
      <div className="payment-list">
        <div className="payment-list-heading"><strong>Recent payment sessions</strong><span>Latest 8</span></div>
        {overview.recent.length ? overview.recent.map((payment) => <div className="payment-row" key={payment.receipt}>
          <span className="payment-reference"><strong>{payment.receipt || "Payment session"}</strong><small>{payment.orderId ? `Order ${payment.orderId}` : new Date(payment.createdAt).toLocaleDateString()}</small></span>
          <span className={`payment-badge payment-badge-${payment.status}`}>{payment.status}</span>
          {payment.failureAttempts > 0 && <small className="payment-attempt-note">{payment.failureAttempts} failed {payment.failureAttempts === 1 ? "attempt" : "attempts"}</small>}
          <strong className="payment-amount">{money(payment.total)}</strong>
        </div>) : <div className="quiet-empty"><CreditCard size={18} /><span>No payment sessions yet.</span></div>}
      </div>
    </> : <div className="quiet-empty"><CreditCard size={18} /><span>Payment summary could not be loaded.</span></div>}
  </section>;
}

function ProductSearchOverview({ overview, refreshing, onRefresh }: { overview: ProductSearchAnalytics | null; refreshing: boolean; onRefresh: () => void }) {
  return <section className="admin-card product-search-overview">
    <div className="card-heading"><div><h2>Product search trends</h2><p>Matching catalog searches from the last {overview?.periodDays || 30} days. Counts are approximate unique browsers.</p></div><button className="outline-button" type="button" disabled={refreshing} onClick={onRefresh}>{refreshing ? "Refreshing…" : "Refresh"}</button></div>
    {overview ? <>
      <div className="search-analytics-summary">
        <div><strong>{overview.totalSearches}</strong><span>Product searches</span></div>
        <div><strong>{overview.uniqueBrowsers}</strong><span>Unique browsers</span></div>
      </div>
      {overview.products.length ? <div className="search-analytics-list">
        <div className="search-analytics-row search-analytics-header"><strong>PRODUCT</strong><strong>SEARCHES</strong><strong>UNIQUE BROWSERS</strong></div>
        {overview.products.map((product) => <div className="search-analytics-row" key={product.productId}>
          <strong>{product.productName}</strong><span>{product.searches}</span><span>{product.uniqueBrowsers}</span>
        </div>)}
      </div> : <div className="quiet-empty"><Search size={18} /><span>No matching product searches yet.</span></div>}
      <p className="search-analytics-note">Only searches matching catalog products are counted. Visitor IDs are anonymous browser IDs, not verified people.</p>
    </> : <div className="quiet-empty"><Search size={18} /><span>Product search analytics could not be loaded.</span></div>}
  </section>;
}

function SalesChart({ orders }: { orders: Order[] }) {
  const dates = Array.from({ length: 30 }, (_, index) => {
    const date = new Date();
    date.setHours(0, 0, 0, 0);
    date.setDate(date.getDate() - 29 + index);
    const total = orders.filter((order) => order.status !== "Cancelled" && new Date(order.createdAt).toDateString() === date.toDateString()).reduce((sum, order) => sum + order.total, 0);
    return { date, total };
  });
  const peak = Math.max(1, ...dates.map((day) => day.total));
  const points = dates.map((day, index) => `${(index * 640 / 29).toFixed(1)},${(150 - day.total / peak * 130).toFixed(1)}`).join(" ");
  const labels = [peak, peak * .75, peak * .5, peak * .25, 0];
  const tickIndexes = [0, 7, 14, 21, 29];
  return <><div className="chart-area"><div className="chart-y-labels">{labels.map((value, index) => <span key={index}>{money(value)}</span>)}</div><svg viewBox="0 0 640 160" preserveAspectRatio="none" className="chart"><defs><linearGradient id="chartFill" x1="0" x2="0" y1="0" y2="1"><stop offset="0%" stopColor="#a9c5ac" stopOpacity=".33" /><stop offset="100%" stopColor="#a9c5ac" stopOpacity="0" /></linearGradient></defs><polygon points={`0,160 ${points} 640,160`} fill="url(#chartFill)" /><polyline points={points} fill="none" stroke="#719779" strokeWidth="2.5" vectorEffect="non-scaling-stroke" /></svg><div className="chart-x-labels">{tickIndexes.map((index) => <span key={index}>{dates[index].date.toLocaleDateString(undefined, { month: "short", day: "numeric" })}</span>)}</div></div><div className="chart-legend"><span><i /> Revenue per day</span></div></>;
}

function ProductManager({ products, onNew, onEdit, onDelete }: { products: Product[]; onNew: () => void; onEdit: (product: Product) => void; onDelete: (product: Product) => void }) {
  const [searchTerm, setSearchTerm] = useState("");
  const normalizedSearch = searchTerm.trim().toLowerCase();
  const visibleProducts = products.filter((product) =>
    `${product.name} ${product.category} ${product.id}`.toLowerCase().includes(normalizedSearch),
  );
  return <section className="admin-card table-card"><div className="table-toolbar"><div className="admin-search"><Search size={15} /><input aria-label="Search products" title="Search products" placeholder="Search products..." value={searchTerm} onChange={(event) => setSearchTerm(event.target.value)} /></div><button className="outline-button" title="Filter products"><Filter size={14} /> Filter</button><span className="table-count">{visibleProducts.length} products</span></div><div className="table-scroll"><table><thead><tr><th>PRODUCT</th><th>STATUS</th><th>INVENTORY</th><th>PRICE (250G / 500G)</th><th>CATEGORY</th><th></th></tr></thead><tbody>{visibleProducts.map((product) => <tr key={product.id}><td><div className="table-product"><img src={product.image} alt="" /><span><strong>{product.name}</strong><small>{product.id}</small></span></div></td><td><span className="status-pill status-active"><i /> Active</span></td><td><span className={product.stock < 10 ? "stock-low" : ""}>{product.stock} in stock</span></td><td><strong>{money(product.price)} / {money(product.price500)}</strong>{product.compareAt && <del className="table-compare">{money(product.compareAt)}</del>}</td><td>{product.category}</td><td><div className="row-actions"><button onClick={() => onEdit(product)} aria-label={`Edit ${product.name}`} title={`Edit ${product.name}`}><Pencil size={15} /></button><button onClick={() => onDelete(product)} aria-label={`Remove ${product.name}`} title={`Remove ${product.name}`}><X size={16} /></button></div></td></tr>)}</tbody></table></div>{!visibleProducts.length && <div className="quiet-empty">{normalizedSearch ? "No products match your search." : "No products in your catalog yet."}</div>}<div className="table-footer"><span>Showing {visibleProducts.length} of {products.length} products</span><button onClick={onNew}>Add another product <Plus size={14} /></button></div></section>;
}

function OrderList({ orders, onUpdate, onShiprocket, shippingPendingId, onRefreshTracking, onAdminRefreshTracking, trackingPendingId, returnPolicy, onRequestReturn, returnPendingId, onRefreshReturnTracking, onAdminRefreshReturnTracking, returnTrackingPendingId, onRefreshExchangeTracking, onAdminRefreshExchangeTracking, exchangeTrackingPendingId, onReviewReturn, onIssueReturnRefund, onCreateExchangeShipment, returnReviewPendingId, compact = false }: { orders: Order[]; onUpdate?: (order: Order, status: string) => void; onShiprocket?: (order: Order) => void; shippingPendingId?: string | null; onRefreshTracking?: (order: Order) => void; onAdminRefreshTracking?: (order: Order) => void; trackingPendingId?: string | null; returnPolicy?: ReturnPolicy; onRequestReturn?: (order: Order, reason: string) => void; returnPendingId?: string | null; onRefreshReturnTracking?: (order: Order) => void; onAdminRefreshReturnTracking?: (order: Order) => void; returnTrackingPendingId?: string | null; onRefreshExchangeTracking?: (order: Order) => void; onAdminRefreshExchangeTracking?: (order: Order) => void; exchangeTrackingPendingId?: string | null; onReviewReturn?: (order: Order, decision: "approve" | "reject", resolution?: "Refund" | "Exchange", rejectionReason?: string) => void; onIssueReturnRefund?: (order: Order) => void; onCreateExchangeShipment?: (order: Order) => void; returnReviewPendingId?: string | null; compact?: boolean }) {
  const [searchTerm, setSearchTerm] = useState("");
  const [returnReasons, setReturnReasons] = useState<Record<string, string>>({});
  const [returnResolutions, setReturnResolutions] = useState<Record<string, "Refund" | "Exchange">>({});
  if (compact) return <div className="tracking-results">{orders.map((order) => {
    const returnRequest = order.returnRequest;
    const deliveredAt = Date.parse(order.deliveredAtUtc || order.createdAt);
    const withinReturnWindow = returnPolicy
      ? Number.isFinite(deliveredAt) && Date.now() <= deliveredAt + returnPolicy.returnWindowDays * 86400000
      : false;
    const canRequestReturn = returnPolicy?.enabled &&
      order.status.toLowerCase() === "delivered" &&
      withinReturnWindow &&
      (!returnRequest || returnRequest.status.toLowerCase() === "rejected");
    const orderMessage = [
      `Hello, I need help with order ${order.id}.`,
      `Items: ${order.items.map((item) => `${item.quantity} x ${item.name} (${item.size || "250g"})`).join(", ")}`,
      `Total: ${money(order.total)}`,
      `Status: ${order.status}`,
      ...(order.awbCode ? [`Tracking ID: ${order.awbCode}`] : []),
      ...(order.trackingUrl ? [`Tracking link: ${order.trackingUrl}`] : []),
    ].join("\n");
    return <div className="tracking-order" key={order.id}>
      <div className="tracking-order-top"><span className="status-pill"><i /> {order.status === "Shipped" ? "Dispatched" : order.status}</span><span>{new Date(order.createdAt).toLocaleDateString(undefined, { month: "short", day: "numeric", year: "numeric" })}</span></div>
      <strong>{order.id}</strong>
      <div className="tracking-items">{order.items.map((item) => <span key={`${item.productId}-${item.size || "250g"}`}>{item.quantity} × {item.name} · {item.size || "250g"}</span>)}</div>
      <div className="tracking-progress"><span className={["Processing", "Packed", "Shipped", "Delivered"].includes(order.status) ? "done" : ""} /><i /><span className={["Packed", "Shipped", "Delivered"].includes(order.status) ? "done" : ""} /><i /><span className={["Shipped", "Delivered"].includes(order.status) ? "done" : ""} /><i /><span className={order.status === "Delivered" ? "done" : ""} /></div>
      <div className="progress-labels"><span>Confirmed</span><span>Packed</span><span>Dispatched</span><span>Delivered</span></div>
      {order.shiprocketOrderId && <div className="tracking-shipment-details">Shiprocket order ID <strong>{order.shiprocketOrderId}</strong></div>}
      {order.awbCode && <div className="tracking-shipment-details">Tracking ID <strong>{order.awbCode}</strong>{order.courierName && <span> · {order.courierName}</span>}</div>}
      {order.trackingHistory?.length ? <ol className="tracking-history">{[...order.trackingHistory].reverse().map((event, index) => <li key={event.eventId || `${event.status}-${event.occurredAt}-${index}`}><strong>{event.status}</strong><time>{new Date(event.occurredAt).toLocaleString()}</time>{event.location && <span>{event.location}</span>}{event.description && event.description !== event.status && <small>{event.description}</small>}</li>)}</ol> : null}
      {returnRequest && <section className="customer-return-card">
        <div className="customer-return-heading"><strong>Return · {returnRequest.status}</strong>{returnRequest.resolution && <span>{returnRequest.resolution}</span>}</div>
        <p>{returnRequest.reason}</p>
        {returnRequest.rejectionReason && <small>Reason: {returnRequest.rejectionReason}</small>}
        {returnRequest.awbCode && <div className="tracking-shipment-details">Return AWB <strong>{returnRequest.awbCode}</strong>{returnRequest.courierName && <span> · {returnRequest.courierName}</span>}</div>}
        {returnRequest.trackingHistory?.length ? <ol className="tracking-history">{[...returnRequest.trackingHistory].reverse().map((event, index) => <li key={event.eventId || `${event.status}-${event.occurredAt}-${index}`}><strong>{event.status}</strong><time>{new Date(event.occurredAt).toLocaleString()}</time>{event.location && <span>{event.location}</span>}</li>)}</ol> : null}
        <div className="tracking-order-actions">
          {returnRequest.trackingUrl && <a className="shipment-tracking-link" href={returnRequest.trackingUrl} target="_blank" rel="noreferrer">Track return <ArrowUpRight size={13} /></a>}
          {returnRequest.awbCode && onRefreshReturnTracking && <button className="outline-button tracking-refresh" type="button" disabled={returnTrackingPendingId === order.id} onClick={() => onRefreshReturnTracking(order)}>{returnTrackingPendingId === order.id ? "Refreshing…" : "Refresh return tracking"}</button>}
        </div>
        {returnRequest.replacementShipment && <div className="customer-return-replacement">
          <strong>Replacement shipment</strong>
          {returnRequest.replacementShipment.awbCode && <span>AWB {returnRequest.replacementShipment.awbCode}{returnRequest.replacementShipment.courierName ? ` · ${returnRequest.replacementShipment.courierName}` : ""}</span>}
          {returnRequest.replacementShipment.trackingHistory?.length ? <ol className="tracking-history">{[...returnRequest.replacementShipment.trackingHistory].reverse().map((event, index) => <li key={event.eventId || `${event.status}-${event.occurredAt}-${index}`}><strong>{event.status}</strong><time>{new Date(event.occurredAt).toLocaleString()}</time>{event.location && <span>{event.location}</span>}</li>)}</ol> : null}
          <div className="tracking-order-actions">
            {returnRequest.replacementShipment.trackingUrl && <a className="shipment-tracking-link" href={returnRequest.replacementShipment.trackingUrl} target="_blank" rel="noreferrer">Track replacement <ArrowUpRight size={13} /></a>}
            {returnRequest.replacementShipment.awbCode && onRefreshExchangeTracking && <button className="outline-button tracking-refresh" type="button" disabled={exchangeTrackingPendingId === order.id} onClick={() => onRefreshExchangeTracking(order)}>{exchangeTrackingPendingId === order.id ? "Refreshing…" : "Refresh replacement tracking"}</button>}
          </div>
        </div>}
      </section>}
      <div className="tracking-order-actions">
        {order.trackingUrl && <a className="shipment-tracking-link" href={order.trackingUrl} target="_blank" rel="noreferrer">Track shipment <ArrowUpRight size={13} /></a>}
        {order.awbCode && onRefreshTracking && <button className="outline-button tracking-refresh" type="button" disabled={trackingPendingId === order.id} onClick={() => onRefreshTracking(order)}>{trackingPendingId === order.id ? "Refreshing…" : "Refresh tracking"}</button>}
        {!order.awbCode && <span className="tracking-pending">Carrier tracking starts after an AWB is assigned.</span>}
        {PUBLIC_WHATSAPP_NUMBER && <a className="whatsapp-order-link" href={whatsAppLink(PUBLIC_WHATSAPP_NUMBER, orderMessage)} target="_blank" rel="noreferrer"><MessageCircle size={13} /> Message us on WhatsApp</a>}
      </div>
      {canRequestReturn && onRequestReturn && <form className="customer-return-form" onSubmit={(event) => {
        event.preventDefault();
        const reason = returnReasons[order.id]?.trim();
        if (reason) onRequestReturn(order, reason);
      }}>
        <label>Request a return<textarea required maxLength={1000} value={returnReasons[order.id] || ""} onChange={(event) => setReturnReasons((current) => ({ ...current, [order.id]: event.target.value }))} placeholder="Tell us why you’d like to return this order." /></label>
        <small>Requests are available for {returnPolicy?.returnWindowDays} days after delivery.</small>
        <button className="outline-button" type="submit" disabled={returnPendingId === order.id}>{returnPendingId === order.id ? "Submitting…" : "Submit return request"} <ArrowRight size={13} /></button>
      </form>}
      {!returnRequest && returnPolicy?.enabled && order.status.toLowerCase() === "delivered" && !withinReturnWindow && <p className="return-window-ended">The return window for this order has ended.</p>}
      <div className="tracking-total">Order total <strong>{money(order.total)}</strong></div>
    </div>;
  })}</div>;
  const normalizedSearch = searchTerm.trim().toLowerCase();
  const visibleOrders = orders.filter((order) =>
    [order.id, order.customer, order.email, order.status, order.awbCode, order.shiprocketOrderId]
      .filter(Boolean)
      .some((value) => String(value).toLowerCase().includes(normalizedSearch)),
  );
  return <section className="admin-card table-card order-table-card"><div className="table-toolbar"><div className="admin-search"><Search size={15} /><input aria-label="Search orders" title="Search orders by order number, customer, email, or tracking ID" placeholder="Search by order, customer, email, or tracking ID..." value={searchTerm} onChange={(event) => setSearchTerm(event.target.value)} /></div><button className="outline-button" title="Filter orders"><Filter size={14} /> Filter</button><span className="table-count">{visibleOrders.length} orders</span></div><div className="table-scroll"><table><thead><tr><th>ORDER</th><th>DATE</th><th>CUSTOMER</th><th>ITEMS</th><th>STATUS</th><th>TOTAL</th><th>SHIPPING</th></tr></thead><tbody>{visibleOrders.map((order) => {
    const customerMessage = [
      `Hello ${order.customer},`,
      `Shipping update for order ${order.id}: ${order.status}.`,
      ...(order.awbCode ? [`Tracking ID: ${order.awbCode}`] : []),
      ...(order.courierName ? [`Courier: ${order.courierName}`] : []),
      ...(order.trackingUrl ? [`Track here: ${order.trackingUrl}`] : []),
    ].join("\n");
    const returnRequest = order.returnRequest;
    return <tr key={order.id}>
      <td><strong className="order-id">{order.id}</strong></td>
      <td>{new Date(order.createdAt).toLocaleDateString(undefined, { month: "short", day: "numeric", year: "numeric" })}</td>
      <td><div className="customer-cell"><strong>{order.customer}</strong><small>{order.email}</small></div></td>
      <td>{order.items.reduce((sum, item) => sum + item.quantity, 0)} items</td>
      <td><select className={`status-select ${order.status.toLowerCase()}`} aria-label={`Update status for ${order.id}`} value={order.status} onChange={(event) => onUpdate?.(order, event.target.value)}><option>Processing</option><option>Packed</option><option>Shipped</option><option>Delivered</option><option>Cancelled</option></select></td>
      <td><strong>{money(order.total)}</strong></td>
      <td><div className="order-shipping-actions">
        {returnRequest && <div className="admin-return-controls">
          <strong>Return · {returnRequest.status}</strong>
          {returnRequest.resolution && <small>{returnRequest.resolution}</small>}
          {returnRequest.awbCode && onAdminRefreshReturnTracking && <button className="outline-button tracking-refresh" disabled={returnTrackingPendingId === order.id} onClick={() => onAdminRefreshReturnTracking(order)}>{returnTrackingPendingId === order.id ? "Refreshing…" : "Refresh return"}</button>}
          {returnRequest.replacementShipment?.awbCode && onAdminRefreshExchangeTracking && <button className="outline-button tracking-refresh" disabled={exchangeTrackingPendingId === order.id} onClick={() => onAdminRefreshExchangeTracking(order)}>{exchangeTrackingPendingId === order.id ? "Refreshing…" : "Refresh replacement"}</button>}
          {returnRequest.status === "Requested" && <>
            <select aria-label={`Return resolution for ${order.id}`} value={returnResolutions[order.id] || "Refund"} onChange={(event) => setReturnResolutions((current) => ({ ...current, [order.id]: event.target.value as "Refund" | "Exchange" }))}><option value="Refund">Refund</option><option value="Exchange">Exchange</option></select>
            <button className="outline-button shipment-button" disabled={returnReviewPendingId === order.id} onClick={() => onReviewReturn?.(order, "approve", returnResolutions[order.id] || "Refund")}>Approve</button>
            <button className="text-button" disabled={returnReviewPendingId === order.id} onClick={() => { const reason = window.prompt("Why is this return being rejected?")?.trim(); if (reason) onReviewReturn?.(order, "reject", undefined, reason); }}>Reject</button>
          </>}
          {returnRequest.status === "Approved" && <button className="outline-button shipment-button" disabled={returnReviewPendingId === order.id} onClick={() => onReviewReturn?.(order, "approve", returnRequest.resolution as "Refund" | "Exchange")}>Retry return shipment</button>}
          {returnRequest.status === "Returned - refund due" && <button className="outline-button shipment-button" disabled={returnReviewPendingId === order.id} onClick={() => onIssueReturnRefund?.(order)}>Issue refund</button>}
          {(returnRequest.status === "Returned - exchange due" || returnRequest.status === "Exchange replacement pending") && <>
            <small>Replacement uses the original order items.</small>
            <button className="outline-button shipment-button" disabled={returnReviewPendingId === order.id} onClick={() => onCreateExchangeShipment?.(order)}>{returnReviewPendingId === order.id ? "Creating…" : returnRequest.status === "Exchange replacement pending" ? "Retry replacement" : "Create replacement"}</button>
          </>}
        </div>}
        {order.trackingUrl && <a className="shipment-tracking-link" href={order.trackingUrl} target="_blank" rel="noreferrer">Track <ArrowUpRight size={12} /></a>}
        {order.awbCode && onAdminRefreshTracking && <button className="outline-button tracking-refresh" disabled={trackingPendingId === order.id} onClick={() => onAdminRefreshTracking(order)}>{trackingPendingId === order.id ? "Refreshing…" : "Refresh tracking"}</button>}
        {(!order.pickupRequested || !order.awbCode) && <button className="outline-button shipment-button" disabled={!order.shipping || !onShiprocket || order.status.toLowerCase() === "cancelled" || shippingPendingId === order.id} onClick={() => onShiprocket?.(order)}>{shippingPendingId === order.id ? "Creating…" : order.shiprocketOrderId ? "Continue shipment" : "Create shipment"}</button>}
        {order.shipping?.phone && <a className="whatsapp-order-link" href={whatsAppLink(order.shipping.phone, customerMessage)} target="_blank" rel="noreferrer"><MessageCircle size={12} /> Message customer</a>}
      </div></td>
    </tr>;
  })}</tbody></table></div>{!visibleOrders.length && <div className="quiet-empty"><Package size={20} />{normalizedSearch ? "No orders match your search." : "Your orders will appear here."}</div>}<div className="table-footer"><span>Showing {visibleOrders.length} of {orders.length} orders</span><span>Up to date <Check size={13} /></span></div></section>;
}

function CustomerList({ customers, orders }: { customers: Customer[]; orders: Order[] }) {
  const [searchTerm, setSearchTerm] = useState("");
  const normalizedSearch = searchTerm.trim().toLowerCase();
  const visibleCustomers = customers.filter((customer) =>
    [customer.name, customer.email, customer.phone]
      .filter(Boolean)
      .some((value) => String(value).toLowerCase().includes(normalizedSearch)),
  );
  return <section className="admin-card table-card"><div className="table-toolbar"><div className="admin-search"><Search size={15} /><input aria-label="Search customers" title="Search customers by name, email, or phone" placeholder="Search by customer name, email, or phone..." value={searchTerm} onChange={(event) => setSearchTerm(event.target.value)} /></div><button className="outline-button" title="Filter customers"><Filter size={14} /> Filter</button><span className="table-count">{visibleCustomers.length} customers</span></div><div className="table-scroll"><table><thead><tr><th>CUSTOMER</th><th>ORDERS</th><th>SPENT</th><th>PHONE</th><th>JOINED</th></tr></thead><tbody>{visibleCustomers.map((customer) => { const customerOrders = orders.filter((order) => order.email === customer.email); return <tr key={customer.id}><td><div className="customer-profile"><span>{customer.name.slice(0, 1).toUpperCase()}</span><div><strong>{customer.name}</strong><small>{customer.email}</small></div></div></td><td>{customerOrders.length}</td><td><strong>{money(customerOrders.reduce((sum, order) => sum + order.total, 0))}</strong></td><td>{customer.phone || "—"}</td><td>{customer.createdAt ? new Date(customer.createdAt).toLocaleDateString(undefined, { month: "short", year: "numeric" }) : "—"}</td></tr>; })}</tbody></table></div>{!visibleCustomers.length && <div className="quiet-empty"><Users size={20} />{normalizedSearch ? "No customers match your search." : "Customer accounts will appear here when they sign up."}</div>}<div className="table-footer"><span>Showing {visibleCustomers.length} of {customers.length} customer accounts</span><span>Updated just now <Check size={13} /></span></div></section>;
}

function ProductOptions({ product, size, quantity, available, onSizeChange, onQuantityChange, onAdd }: { product: Product; size: PackSize; quantity: number; available: number; onSizeChange: (size: PackSize) => void; onQuantityChange: (quantity: number) => void; onAdd: () => void }) {
  return <div className="product-options"><p>Choose your pack size and how many you’d like.</p><div className="pack-choice-grid">{(["250g", "500g"] as const).map((pack) => <button key={pack} className={`pack-choice ${size === pack ? "selected" : ""}`} aria-pressed={size === pack} onClick={() => onSizeChange(pack)}><span>{pack}</span><strong>{money(packPrice(product, pack))}</strong><small>{pack === "250g" ? "A little to try" : "A bigger share"}</small></button>)}</div><div className="pack-quantity-row"><span><strong>Quantity</strong><small>{available} pack{available === 1 ? "" : "s"} available</small></span><div className="quantity-control"><button disabled={quantity <= 1} onClick={() => onQuantityChange(Math.max(1, quantity - 1))} aria-label="Decrease quantity" title="Decrease quantity"><Minus size={12} /></button><input aria-label="Quantity" title="Quantity" type="number" min={1} max={Math.max(1, available)} value={quantity} onChange={(event) => onQuantityChange(Math.min(Math.max(1, Number(event.target.value) || 1), Math.max(1, available)))} /><button disabled={quantity >= available} onClick={() => onQuantityChange(Math.min(available, quantity + 1))} aria-label="Increase quantity" title="Increase quantity"><Plus size={12} /></button></div></div><button className="button button-dark full-button" disabled={!available} onClick={onAdd}>{available ? `Add ${quantity} to bag · ${money(packPrice(product, size) * quantity)}` : "Out of stock"} <ShoppingBag size={15} /></button></div>;
}

function CartPage({ cart, subtotal, products, footerSettings, footerLeftProduct, footerRightProduct, onSubscribe, onQuantity, onCheckout, onAdd, onHome, onProducts, onStory }: {
  cart: CartLine[];
  subtotal: number;
  products: Product[];
  footerSettings: StorefrontFooterSettings;
  footerLeftProduct: Product | null;
  footerRightProduct: Product | null;
  onSubscribe: (event: FormEvent<HTMLFormElement>) => void;
  onQuantity: (id: string, size: PackSize, delta: number) => void;
  onCheckout: () => void;
  onAdd: (product: Product) => void;
  onHome: () => void;
  onProducts: () => void;
  onStory: () => void;
}) {
  const itemCount = cart.reduce((total, line) => total + line.quantity, 0);
  const recommendations = products.filter((product) =>
    product.stock > 0 && !cart.some((line) => line.product.id === product.id),
  ).slice(0, 3);

  return <>
    <main className="cart-page">
      <div className="cart-page-shell">
        <nav className="cart-breadcrumb" aria-label="Breadcrumb">
          <button onClick={onHome}>Home</button><ChevronRight size={13} /><span>Your bag</span>
        </nav>
        <header className="cart-page-heading">
          <div><span className="eyebrow"><span className="eyebrow-line" /> YOUR LITTLE BAG</span><h1>Your basket of <em>good things.</em></h1><p>Thoughtfully made favourites, gathered in one place.</p></div>
          <span className="cart-page-count"><ShoppingBag size={17} /> {itemCount} {itemCount === 1 ? "item" : "items"}</span>
        </header>

        {cart.length ? <div className="cart-page-layout">
          <div className="cart-page-main">
            <div className="cart-section-heading"><span>YOUR ITEMS <small>{cart.length} {cart.length === 1 ? "product" : "products"}</small></span><button onClick={onProducts}>Continue shopping <ArrowRight size={14} /></button></div>
            <div className="cart-page-items">
              {cart.map(({ product, size, quantity }) => <article className="cart-page-item" key={`${product.id}-${size}`}>
                <img className="cart-page-item-image" src={product.image || imageFallback} alt={product.name} />
                <div className="cart-page-item-details">
                  <span className="cart-page-item-category">{product.category} <i /> {size}</span>
                  <h2>{product.name}</h2>
                  <span className="cart-page-unit-price">{money(packPrice(product, size))} <small>/ pack</small></span>
                  <div className="cart-page-item-controls">
                    <div className="quantity-control cart-page-quantity">
                      <button onClick={() => onQuantity(product.id, size, -1)} aria-label={`Decrease ${product.name} quantity`}><Minus size={13} /></button>
                      <span>{quantity}</span>
                      <button onClick={() => onQuantity(product.id, size, 1)} aria-label={`Increase ${product.name} quantity`}><Plus size={13} /></button>
                    </div>
                    <button className="cart-page-remove" onClick={() => onQuantity(product.id, size, -quantity)}><X size={13} /> Remove</button>
                  </div>
                </div>
                <strong className="cart-page-line-total">{money(packPrice(product, size) * quantity)}</strong>
              </article>)}
            </div>

            <div className="cart-page-promises">
              <span><Leaf size={17} /><span><strong>Made with care</strong><small>Traditional recipes, always</small></span></span>
              <span><Package size={17} /><span><strong>Packed with love</strong><small>Ready for your table</small></span></span>
              <span><ShieldCheck size={17} /><span><strong>Secure checkout</strong><small>Your details stay safe</small></span></span>
            </div>

            {recommendations.length > 0 && <section className="cart-recommendations">
              <div className="cart-section-heading"><span>MADE FOR YOUR TABLE <small>You may also love</small></span></div>
              <div className="cart-recommendation-grid">{recommendations.map((product) => <article className="cart-recommendation" key={product.id}>
                <img src={product.image || imageFallback} alt={product.name} />
                <div><small>{product.category}</small><strong>{product.name}</strong><span>From {money(product.price)}</span></div>
                <button aria-label={`Add ${product.name} to bag`} title={`Add ${product.name} to bag`} onClick={() => onAdd(product)}><Plus size={17} /></button>
              </article>)}</div>
            </section>}
          </div>

          <aside className="cart-summary-card">
            <span className="eyebrow"><span className="eyebrow-line" /> A LITTLE SUMMARY</span>
            <h2>Your order</h2>
            <div className="cart-summary-row"><span>Items ({itemCount})</span><strong>{money(subtotal)}</strong></div>
            <div className="cart-summary-row"><span>Delivery</span><strong>{subtotal >= FREE_SHIPPING_THRESHOLD ? "Complimentary" : "At checkout"}</strong></div>
            <div className="cart-page-shipping">
              <div className="shipping-meter"><span>{subtotal >= FREE_SHIPPING_THRESHOLD ? "Lovely! You’ve unlocked complimentary shipping." : `Add ${money(FREE_SHIPPING_THRESHOLD - subtotal)} for complimentary shipping`}</span><div><i style={{ width: `${Math.min(100, subtotal / FREE_SHIPPING_THRESHOLD * 100)}%` }} /></div></div>
            </div>
            <div className="cart-summary-total"><span>Subtotal</span><strong>{money(subtotal)}</strong></div>
            <small className="cart-summary-note">Taxes and any delivery charges are calculated at checkout.</small>
            <button className="button button-dark cart-checkout-button" onClick={onCheckout}>Continue to checkout <ArrowRight size={16} /></button>
            <button className="cart-continue-button" onClick={onProducts}>Keep browsing <ArrowRight size={14} /></button>
            <div className="secure-note"><ShieldCheck size={14} /> A safe and secure checkout</div>
          </aside>
        </div> : <section className="cart-page-empty">
          <span className="cart-empty-art"><ShoppingBag size={34} /><Heart size={17} /></span>
          <span className="eyebrow"><span className="eyebrow-line" /> A FRESH START</span>
          <h2>Your bag is waiting<br />for something <em>lovely.</em></h2>
          <p>Discover thoughtfully made sweets and pickles for your table.</p>
          <button className="button button-dark" onClick={onProducts}>Explore the collection <ArrowRight size={15} /></button>
        </section>}
      </div>
    </main>
    <StoreFooter footerSettings={footerSettings} leftProduct={footerLeftProduct} rightProduct={footerRightProduct} onSubscribe={onSubscribe} onHome={onHome} onProducts={onProducts} onStory={onStory} />
  </>;
}

function WishlistPage({ products, loading, onAdd, onRemove, onProducts, onHome, onStory, footerSettings, footerLeftProduct, footerRightProduct, onSubscribe }: {
  products: Product[];
  loading: boolean;
  onAdd: (product: Product, size: PackSize, source: HTMLElement) => void;
  onRemove: (productId: string) => void;
  onProducts: () => void;
  onHome: () => void;
  onStory: () => void;
  footerSettings: StorefrontFooterSettings;
  footerLeftProduct: Product | null;
  footerRightProduct: Product | null;
  onSubscribe: (event: FormEvent<HTMLFormElement>) => void;
}) {
  const [selectedSizes, setSelectedSizes] = useState<Record<string, PackSize>>({});

  return <>
    <main className="cart-page wishlist-page">
      <div className="cart-page-shell">
        <nav className="cart-breadcrumb" aria-label="Breadcrumb">
          <button onClick={onHome}>Home</button><ChevronRight size={13} /><span>Your wishlist</span>
        </nav>
        <header className="cart-page-heading">
          <div><span className="eyebrow"><span className="eyebrow-line" /> SAVED WITH LOVE</span><h1>Your <em>wishlist.</em></h1><p>All the good things you’ve saved for later.</p></div>
          <span className="cart-page-count"><Heart size={17} /> {products.length} {products.length === 1 ? "item" : "items"}</span>
        </header>

        {loading ? <div className="loading-state"><div className="spinner" /> Gathering your wishlist...</div> : products.length ? (
          <div className="wishlist-product-grid">
            {products.map((product) => {
              const size = selectedSizes[product.id] || "250g";
              return <article className="wishlist-product" key={product.id}>
                <div className="wishlist-product-image-wrap">
                  <img src={product.image || imageFallback} alt={product.name} />
                  <button type="button" className="wishlist-remove" aria-label={`Remove ${product.name} from wishlist`} title={`Remove ${product.name} from wishlist`} onClick={() => onRemove(product.id)}><Heart size={18} fill="currentColor" /></button>
                </div>
                <div className="wishlist-product-info">
                  <span className="product-category">{product.category}</span>
                  <h2>{product.name}</h2>
                  <label className="wishlist-size">Pack size
                    <select value={size} onChange={(event) => setSelectedSizes((current) => ({ ...current, [product.id]: event.currentTarget.value as PackSize }))}>
                      <option value="250g">250g · {money(product.price)}</option>
                      <option value="500g">500g · {money(product.price500)}</option>
                    </select>
                  </label>
                  <button type="button" className="button button-dark full-button wishlist-add-button" disabled={product.stock <= 0} onClick={(event) => onAdd(product, size, event.currentTarget)}>
                    {product.stock > 0 ? <>Add to cart · {money(packPrice(product, size))} <ShoppingBag size={15} /></> : "Out of stock"}
                  </button>
                </div>
              </article>;
            })}
          </div>
        ) : <section className="cart-page-empty">
          <span className="cart-empty-art"><Heart size={34} /></span>
          <span className="eyebrow"><span className="eyebrow-line" /> SAVED FOR ANOTHER DAY</span>
          <h2>Your wishlist is waiting<br />for something <em>lovely.</em></h2>
          <p>Tap the heart on any product to save it here.</p>
          <button className="button button-dark" onClick={onProducts}>Explore the collection <ArrowRight size={15} /></button>
        </section>}
      </div>
    </main>
    <StoreFooter footerSettings={footerSettings} leftProduct={footerLeftProduct} rightProduct={footerRightProduct} onSubscribe={onSubscribe} onHome={onHome} onProducts={onProducts} onStory={onStory} />
  </>;
}

function ModalShell({ title, children, onClose, wide = false, className = "" }: { title: string; children: ReactNode; onClose: () => void; wide?: boolean; className?: string }) {
  const accountModal = className === "account-modal";
  const closeButton = <button className="close-button" onClick={onClose} aria-label="Close dialog" title="Close dialog"><X size={19} /></button>;
  return <div className="overlay modal-overlay" onMouseDown={(event) => { if (event.target === event.currentTarget) onClose(); }}><section className={`modal-card ${wide ? "wide" : ""} ${className}`}>
    {accountModal ? <>
      <aside className="account-welcome-panel">
        <img className="account-welcome-logo" src="/siris-home-mades-full-logo.png" alt="Siri’s Home Mades" />
        <div className="account-welcome-copy">
          <span className="account-welcome-eyebrow">MADE WITH CARE</span>
          <h3>Welcome to<br />Siri’s Home Mades</h3>
          <span className="account-welcome-divider"><Heart size={20} /></span>
          <p>Join our happy family and enjoy the goodness of homemade treats.</p>
        </div>
        <div className="account-welcome-benefits">
          <span><Leaf size={17} /> Pure &amp; natural products</span>
          <span><Heart size={17} /> Made with love</span>
          <span><ShieldCheck size={17} /> A healthier you</span>
        </div>
        <p className="account-welcome-footer">Let’s grow together</p>
      </aside>
      <div className="account-form-panel">
        <div className="account-modal-top">{closeButton}</div>
        {children}
      </div>
    </> : <>
      <div className="modal-top"><BrandLogo className="modal-brand-logo" />{closeButton}</div>
      <h2>{title}</h2>
      {children}
    </>}
  </section></div>;
}

function ContactDetails() {
  return <>
    <p className="modal-intro">Questions about an order or one of our products? Reach our team directly.</p>
    <div className="contact-options">
      {PUBLIC_SUPPORT_EMAIL && <a href={`mailto:${PUBLIC_SUPPORT_EMAIL}`}><Mail size={17} /><span><small>Email support</small><strong>{PUBLIC_SUPPORT_EMAIL}</strong></span><ArrowUpRight size={14} /></a>}
      {PUBLIC_WHATSAPP_NUMBER && <a href={whatsAppLink(PUBLIC_WHATSAPP_NUMBER, "Hello, I need help with an order.")} target="_blank" rel="noreferrer"><MessageCircle size={17} /><span><small>WhatsApp support</small><strong>Message our team</strong></span><ArrowUpRight size={14} /></a>}
      {!PUBLIC_SUPPORT_EMAIL && !PUBLIC_WHATSAPP_NUMBER && <p className="modal-intro">Support contact details are not configured yet.</p>}
    </div>
    {PUBLIC_WHATSAPP_NUMBER && <p className="contact-note">WhatsApp opens a message for you to review and send. It is not sent automatically.</p>}
  </>;
}

type SupportMessage = { role: "user" | "assistant"; content: string };

function SupportChat({ user }: { user: User | null }) {
  const [open, setOpen] = useState(false);
  const [ticketMode, setTicketMode] = useState(false);
  const [messages, setMessages] = useState<SupportMessage[]>([
    { role: "assistant", content: "Hi! I can help with our products and general order questions." },
  ]);
  const [question, setQuestion] = useState("");
  const [pending, setPending] = useState(false);
  const [error, setError] = useState("");
  const [ticketResult, setTicketResult] = useState<{ id: string; notified: boolean } | null>(null);
  const messagesRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    if (open && !ticketMode && messagesRef.current) {
      messagesRef.current.scrollTop = messagesRef.current.scrollHeight;
    }
  }, [open, ticketMode, messages, pending]);

  const sendQuestion = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    const content = question.trim();
    if (!content || pending) return;
    const nextMessages = [...messages, { role: "user" as const, content }].slice(-10);
    setMessages(nextMessages);
    setQuestion("");
    setPending(true);
    setError("");
    try {
      const result = await request<{ answer: string }>("/support/chat", {
        method: "POST",
        body: JSON.stringify({ messages: nextMessages }),
      });
      setMessages([...nextMessages, { role: "assistant", content: result.answer }]);
    } catch (requestError) {
      setError((requestError as Error).message);
    } finally {
      setPending(false);
    }
  };

  const submitTicket = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (pending) return;
    const form = new FormData(event.currentTarget);
    setPending(true);
    setError("");
    try {
      const result = await request<{ ticketId: string; adminEmailStatus: string }>("/support/tickets", {
        method: "POST",
        body: JSON.stringify(Object.fromEntries(form.entries())),
      });
      setTicketResult({ id: result.ticketId, notified: result.adminEmailStatus === "sent" });
    } catch (requestError) {
      setError((requestError as Error).message);
    } finally {
      setPending(false);
    }
  };

  return <div className="support-chat">
    {open ? <section className="support-chat-panel" aria-label="Customer support chat">
      <header className="support-chat-header"><div><strong>We’re here to help</strong><small>Ask a question or create a ticket</small></div><button className="close-button" onClick={() => setOpen(false)} aria-label="Close support chat"><X size={17} /></button></header>
      {ticketMode ? <div className="support-ticket-content">
        {ticketResult ? <div className="support-ticket-success">
          <Check size={23} /><strong>Ticket {ticketResult.id} created</strong>
          <p>{ticketResult.notified ? "Our team has been emailed and will follow up." : "Your request is saved, but the admin email alert is not configured. Please contact us directly."}</p>
          {!ticketResult.notified && PUBLIC_WHATSAPP_NUMBER && <a href={whatsAppLink(PUBLIC_WHATSAPP_NUMBER, `I created support ticket ${ticketResult.id} and need help.`)} target="_blank" rel="noreferrer">Message us on WhatsApp <ArrowUpRight size={13} /></a>}
        </div> : <form className="support-chat-form" onSubmit={submitTicket}>
          <p>Tell us what happened and our team will follow up by email.</p>
          <label>Name<input name="name" required maxLength={160} defaultValue={user?.name || ""} /></label>
          <label>Email<input name="email" type="email" required maxLength={320} defaultValue={user?.role === "admin" ? "" : user?.email || ""} /></label>
          <label>Phone <span className="optional">optional</span><input name="phone" type="tel" maxLength={64} defaultValue={user?.phone || ""} /></label>
          <label>How can we help?<textarea name="message" required minLength={10} maxLength={2000} rows={4} /></label>
          {error && <p className="support-chat-error">{error}</p>}
          <button className="button button-dark full-button" disabled={pending}>{pending ? "Creating ticket…" : "Create support ticket"} <ArrowRight size={14} /></button>
        </form>}
        <button className="support-chat-back" onClick={() => { setTicketMode(false); setTicketResult(null); setError(""); }}>Back to chat</button>
      </div> : <>
        <div className="support-chat-messages" ref={messagesRef} aria-live="polite">
          {messages.map((message, index) => <p className={`support-chat-message ${message.role}`} key={`${index}-${message.role}`}>{message.content}</p>)}
          {pending && <p className="support-chat-message assistant">One moment…</p>}
          {error && <p className="support-chat-error">{error}</p>}
        </div>
        <button className="support-chat-escalate" onClick={() => { setTicketMode(true); setError(""); }}>Still need help? Create a support ticket</button>
        <form className="support-chat-input" onSubmit={sendQuestion}><input aria-label="Ask customer support" title="Ask customer support" placeholder="Type your question…" value={question} onChange={(event) => setQuestion(event.target.value)} maxLength={1000} /><button aria-label="Send question" title="Send question" disabled={pending || !question.trim()}><Send size={16} /></button></form>
      </>}
    </section> : <button type="button" className="support-chat-toggle" aria-label="Chat with us" data-tooltip="Chat with us" onClick={() => setOpen(true)}><MessageCircle size={22} /></button>}
  </div>;
}

function AccountForm({ user, onSubmit, onUpdateUsername, onLogout, notify, defaultMode, crmMode }: { user: User | null; onSubmit: (event: FormEvent<HTMLFormElement>) => void; onUpdateUsername: (event: FormEvent<HTMLFormElement>) => void; onLogout: () => void; notify: (message: string) => void; defaultMode: "login" | "signup"; crmMode: boolean }) {
  const [mode, setMode] = useState<"login" | "signup" | "forgot" | "reset">(() =>
    new URLSearchParams(window.location.hash.slice(1)).has("resetToken") ? "reset" : defaultMode,
  );
  const [signupPhoneCountryCode, setSignupPhoneCountryCode] = useState<PhoneCountry["countryCode"]>("IN");
  const [signupPhoneError, setSignupPhoneError] = useState("");
  const submitAccountForm = (event: FormEvent<HTMLFormElement>) => {
    if (!crmMode && mode === "signup") {
      const phone = String(new FormData(event.currentTarget).get("phone") || "");
      const error = getPhoneValidationError(phone, signupPhoneCountryCode);
      setSignupPhoneError(error);
      if (error) {
        event.preventDefault();
        return;
      }
    }
    onSubmit(event);
  };
  if (user) return <div className="account-signed-in"><span className="account-avatar">{user.name.slice(0, 1)}</span><strong>{user.name}</strong><span>{user.email}</span>{crmMode && user.role === "admin" && <form className="stack-form account-username-form" onSubmit={onUpdateUsername}><label>CRM username<input name="username" required minLength={3} maxLength={32} pattern="[A-Za-z0-9][A-Za-z0-9._-]{1,30}[A-Za-z0-9]" defaultValue={user.username || ""} autoComplete="username" /></label><button className="button button-dark full-button">{user.username ? "Update CRM username" : "Set CRM username"}</button></form>}<button className="outline-button signout-button" onClick={onLogout}><LogOut size={15} /> Sign out</button></div>;
  return <>
    <h2 className="account-form-title">{mode === "signup" ? "Create Your Account" : mode === "forgot" ? "Forgot Password?" : mode === "reset" ? "Reset Your Password" : crmMode ? "CRM Sign In" : "Welcome Back"}</h2>
    <p className="modal-intro">{crmMode ? "Sign in to manage your products, orders, and customers." : mode === "forgot" ? "Enter your email and we’ll send you a secure password reset link." : mode === "reset" ? "Choose a new password for your account." : "A more personal kind of good thing. Keep track of your orders and little finds."}</p>
    {!crmMode && (mode === "login" || mode === "signup") && <>
      <button className="google-button" onClick={async () => {
      try {
        const config = await request<{ configured: boolean }>("/auth/google/config");
        if (!config.configured) { notify("Google sign-in needs GOOGLE_CLIENT_ID and GOOGLE_CLIENT_SECRET in the API environment."); return; }
        window.location.assign(apiUrl("/auth/google"));
      } catch (error) { notify((error as Error).message); }
      }}><GoogleMark /> Continue with Google</button>
      <div className="form-separator"><span /> or with your email <span /></div>
    </>}
    <form className="stack-form" onSubmit={submitAccountForm}>
      <input type="hidden" name="mode" value={mode} />
      {crmMode ? <label>Username or admin email<input name="username" required autoComplete="username" placeholder="CRM username or admin email" /></label> : mode === "signup" && <div className="two-fields account-name-fields"><label>First name<input name="firstName" required autoComplete="given-name" /></label><label>Last name<input name="lastName" required autoComplete="family-name" /></label></div>}
      {!crmMode && mode !== "reset" && <label>Email address<input name="email" type="email" required placeholder="you@example.com" autoComplete="email" /></label>}
      {!crmMode && mode === "signup" && <div className="phone-number-field"><label htmlFor="signup-mobile-number">Mobile number</label><span className="phone-number-inputs"><PhoneCountryCodePicker countryCode={signupPhoneCountryCode} onCountryChange={(countryCode) => { setSignupPhoneCountryCode(countryCode); setSignupPhoneError(""); }} /><input type="hidden" name="phoneRegion" value={signupPhoneCountryCode} /><input id="signup-mobile-number" name="phone" type="tel" required maxLength={24} inputMode="tel" placeholder="Mobile number" autoComplete="tel-national" aria-invalid={Boolean(signupPhoneError)} aria-describedby={signupPhoneError ? "signup-phone-error" : undefined} onBlur={(event) => setSignupPhoneError(getPhoneValidationError(event.currentTarget.value, signupPhoneCountryCode))} onChange={(event) => { if (signupPhoneError) setSignupPhoneError(getPhoneValidationError(event.currentTarget.value, signupPhoneCountryCode)); }} /></span>{signupPhoneError && <span id="signup-phone-error" className="field-error" role="alert">{signupPhoneError}</span>}</div>}
      {(crmMode || mode === "login" || mode === "signup" || mode === "reset") && <label>{mode === "reset" ? "New password" : "Password"}<input name="password" type="password" required minLength={crmMode ? undefined : 8} placeholder={crmMode ? "Enter your CRM password" : "At least 8 characters"} autoComplete={mode === "signup" || mode === "reset" ? "new-password" : "current-password"} /></label>}
      {!crmMode && (mode === "signup" || mode === "reset") && <label>Re-enter password<input name="confirmPassword" type="password" required minLength={8} placeholder="Enter your password again" autoComplete="new-password" /></label>}
      {!crmMode && mode === "login" && <button type="button" className="forgot-password-link" onClick={() => setMode("forgot")}>Forgot password?</button>}
      <button className="button button-dark full-button">{crmMode ? "Sign in to CRM" : mode === "signup" ? "Sign up" : mode === "forgot" ? "Send reset link" : mode === "reset" ? "Save new password" : "Login"} <ArrowRight size={15} /></button>
    </form>
    {!crmMode && <p className="switch-mode">{mode === "forgot" || mode === "reset" ? <>Remembered it? <button type="button" onClick={() => setMode("login")}>Back to Login</button></> : <>{mode === "signup" ? "Already found us before?" : "New around here?"} <button type="button" onClick={() => setMode(mode === "signup" ? "login" : "signup")}>{mode === "signup" ? "Login" : "Create an account"}</button></>}</p>}
    {!crmMode && <p className="privacy-note"><ShieldCheck size={12} /> Your details stay yours. Always.</p>}
  </>;
}

function CheckoutForm({
  user,
  shipping,
  review,
  busy,
  onSubmit,
  onApplyCoupon,
  onBack,
  onPay,
}: {
  user: User | null;
  shipping: CheckoutDetails | null;
  review: CheckoutQuote | null;
  busy: boolean;
  onSubmit: (event: FormEvent<HTMLFormElement>) => void;
  onApplyCoupon: (code: string) => void;
  onBack: () => void;
  onPay: () => void;
}) {
  const [firstName, ...remainingName] = (user?.name || "").split(" ");
  const [couponCode, setCouponCode] = useState(review?.pricing.couponCode || "");
  const initialCountryCode = PHONE_COUNTRIES.find((country) =>
    country.name.toLocaleLowerCase() === shipping?.country?.trim().toLocaleLowerCase(),
  )?.countryCode || "IN";
  const [countryCode, setCountryCode] = useState<PhoneCountry["countryCode"]>(initialCountryCode);
  const [state, setState] = useState(shipping?.state || "");
  const [district, setDistrict] = useState("");
  const [phoneError, setPhoneError] = useState("");
  useEffect(() => {
    setCouponCode(review?.pricing.couponCode || "");
  }, [review?.pricing.couponCode]);

  const countryRegions = allCountries.find(([, code]) => code === countryCode)?.[2] || [];
  const states = countryCode === "IN"
    ? INDIA_STATES.map((item) => item.name)
    : countryRegions.map(([name]) => name).sort((first, second) => first.localeCompare(second, "en"));
  const indiaState = countryCode === "IN" ? INDIA_STATES.find((item) => item.name === state) : undefined;
  const districts = indiaState ? getDistricts(indiaState.code).map((item) => item.name).sort((first, second) => first.localeCompare(second, "en")) : [];
  const defaultPhone = shipping?.phone || user?.phone || "";
  const parsedDefaultPhone = parsePhoneNumberFromString(defaultPhone, countryCode);
  const phoneInputDefault = parsedDefaultPhone?.nationalNumber || defaultPhone;

  const changeCountry = (nextCountryCode: PhoneCountry["countryCode"]) => {
    setCountryCode(nextCountryCode);
    setState("");
    setDistrict("");
    setPhoneError("");
  };

  const validatePhone = (phone: string) => {
    return getPhoneValidationError(phone, countryCode);
  };

  const submitCheckoutForm = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    const phone = String(new FormData(event.currentTarget).get("phone") || "");
    const error = validatePhone(phone);
    setPhoneError(error);
    if (!error) onSubmit(event);
  };

  const applyCoupon = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    onApplyCoupon(couponCode);
  };

  return <>
    <p className="modal-intro">A few delivery details, then review your order before secure Razorpay payment.</p>
    <div className="checkout-assurance"><ShieldCheck size={16} /> Secure Razorpay checkout</div>
    {!review ? <form className="stack-form checkout-form" onSubmit={submitCheckoutForm}>
      <div className="two-fields"><label>First name<input name="firstName" required maxLength={80} defaultValue={shipping?.firstName || firstName || ""} autoComplete="given-name" /></label><label>Last name<input name="lastName" required maxLength={80} defaultValue={shipping?.lastName || remainingName.join(" ")} autoComplete="family-name" /></label></div>
      <div className="two-fields"><label>Email address<input name="email" type="email" required defaultValue={shipping?.email || user?.email || ""} placeholder="you@example.com" autoComplete="email" /></label><div className="phone-number-field"><label htmlFor="checkout-phone">Phone number</label><span className="phone-number-inputs"><PhoneCountryCodePicker countryCode={countryCode} onCountryChange={changeCountry} callingCodeFieldName="callingCode" /><input id="checkout-phone" name="phone" type="tel" required maxLength={24} defaultValue={phoneInputDefault} placeholder="Enter your number" autoComplete="tel-national" aria-invalid={Boolean(phoneError)} aria-describedby={phoneError ? "checkout-phone-error" : undefined} onBlur={(event) => setPhoneError(validatePhone(event.currentTarget.value))} onChange={(event) => { if (phoneError) setPhoneError(validatePhone(event.currentTarget.value)); }} /></span>{phoneError && <span id="checkout-phone-error" className="field-error" role="alert">{phoneError}</span>}</div></div>
      <label>Address line 1<input name="address1" required maxLength={200} defaultValue={shipping?.address1 || ""} placeholder="House number and street" autoComplete="address-line1" /></label>
      <label>Address line 2 <span className="optional">(optional)</span><input name="address2" maxLength={200} defaultValue={shipping?.address2 || ""} placeholder="Apartment, suite, floor" autoComplete="address-line2" /></label>
      <label>Nearby landmark <span className="optional">(optional)</span><input name="landmark" maxLength={120} defaultValue={shipping?.landmark || ""} placeholder="A nearby place to help your delivery" /></label>
      <div className="two-fields"><label>Country<select name="countryCode" required value={countryCode} onChange={(event) => changeCountry(event.currentTarget.value as PhoneCountry["countryCode"])} autoComplete="country-name"><option value="">Select a country</option>{PHONE_COUNTRIES.map((country) => <option key={country.countryCode} value={country.countryCode}>{country.name}</option>)}</select></label>{states.length ? <label>State / region<select name="state" required value={state} disabled={!countryCode} onChange={(event) => { setState(event.currentTarget.value); setDistrict(""); }} autoComplete="address-level1"><option value="">Select a state or region</option>{states.map((item) => <option key={item} value={item}>{item}</option>)}</select></label> : <label>State / region<input name="state" required maxLength={100} defaultValue={shipping?.state || ""} disabled={!countryCode} autoComplete="address-level1" /></label>}</div>
      <div className="two-fields">{countryCode === "IN" ? <label>District<select name="city" required value={district} disabled={!state} onChange={(event) => setDistrict(event.currentTarget.value)} autoComplete="address-level2"><option value="">Select a district</option>{districts.map((item) => <option key={item} value={item}>{item}</option>)}</select></label> : <label>City / district<input name="city" required maxLength={100} defaultValue={shipping?.city || ""} autoComplete="address-level2" /> </label>}<label>PIN / postal code<input name="pincode" required minLength={countryCode === "IN" ? 6 : 3} maxLength={countryCode === "IN" ? 6 : 12} pattern={countryCode === "IN" ? "[0-9]{6}" : undefined} inputMode={countryCode === "IN" ? "numeric" : "text"} defaultValue={shipping?.pincode || ""} autoComplete="postal-code" /></label></div>
      <button className="button button-dark full-button" disabled={busy}>{busy ? "Preparing your order…" : "Continue to review"} {!busy && <ArrowRight size={15} />}</button>
    </form> : <div className="checkout-review">
      <div className="checkout-review-heading">
        <div><span className="eyebrow"><span className="eyebrow-line" /> ORDER REVIEW</span><strong>Your good things</strong></div>
        <button type="button" className="checkout-back-button" disabled={busy} onClick={onBack}><Pencil size={12} /> Edit details</button>
      </div>
      <div className="checkout-review-items">
        {review.items.map((item) => <div className="checkout-review-item" key={`${item.productId}-${item.size}`}>
          <img src={item.image || imageFallback} alt="" />
          <div className="checkout-review-item-info"><strong>{item.name}</strong><span>{item.size} · Qty {item.quantity} · {moneyExact(item.unitPrice)} each</span></div>
          <strong className="checkout-review-line-total">{moneyExact(item.lineTotal)}</strong>
        </div>)}
      </div>
      {shipping && <div className="checkout-shipping-summary"><strong>Delivering to {shipping.firstName} {shipping.lastName}</strong><span>{shipping.address1}{shipping.address2 ? `, ${shipping.address2}` : ""}, {shipping.city}, {shipping.state} {shipping.pincode}</span><span>{shipping.email} · {shipping.phone}</span></div>}
      <section className="checkout-coupon-section" aria-label="Coupon codes">
        <form className="checkout-coupon-form" onSubmit={applyCoupon}>
          <label htmlFor="checkout-coupon-code">Coupon code</label>
          <div><input id="checkout-coupon-code" value={couponCode} onChange={(event) => setCouponCode(event.target.value.toUpperCase())} maxLength={32} placeholder="Enter a coupon code" />
            <button type="submit" disabled={busy || (!couponCode.trim() && !review.pricing.couponCode)}>{review.pricing.couponCode?.toUpperCase() === couponCode.trim().toUpperCase() ? "Remove" : busy ? "Checking…" : "Apply"}</button></div>
        </form>
        <p className="checkout-coupon-note">Min. order {money(499)} · one coupon per customer</p>
      </section>
      <div className="checkout-price-summary">
        <div><span>Product subtotal</span><strong>{moneyExact(review.pricing.subtotal)}</strong></div>
        {review.pricing.discountAmount > 0 && <div className="checkout-discount-row"><span>Coupon {review.pricing.couponCode}</span><strong>−{moneyExact(review.pricing.discountAmount)}</strong></div>}
        <div><span>Delivery{review.shippingOption ? ` · ${review.shippingOption.courierName}` : ""}</span><strong>{review.pricing.deliveryFee === 0 ? "Complimentary" : moneyExact(review.pricing.deliveryFee)}</strong></div>
        {review.shippingOption && <div className="checkout-estimate-row"><span>Estimated delivery</span><strong>{formatCheckoutDeliveryEstimate(review.shippingOption)}</strong></div>}
        <div><span>GST {review.pricing.pricesIncludeGst ? `(included at ${review.pricing.gstRate}%)` : `(${review.pricing.gstRate}%)`}</span><strong>{moneyExact(review.pricing.gstAmount)}</strong></div>
        <div className="checkout-total-row"><span>Total payable</span><strong>{moneyExact(review.pricing.total)}</strong></div>
      </div>
      <button type="button" className="button button-dark full-button checkout-pay-button" disabled={busy} onClick={onPay}>
        {busy ? "Opening secure payment…" : <>Pay {moneyExact(review.pricing.total)} <CreditCard size={15} /></>}
      </button>
    </div>}
    <p className="privacy-note"><ShieldCheck size={12} /> Your delivery details are used only to fulfil your order.</p>
  </>;
}

function PaymentVerificationPanel({
  pending,
  busy,
  onCheckAgain,
}: {
  pending: PendingPaymentVerification;
  busy: boolean;
  onCheckAgain: () => void;
}) {
  const paymentReceived = pending.result.paymentStatus === "Paid";
  const canCheckAgain = pending.result.paymentStatus === "Pending" ||
    (paymentReceived && ["pending", "failed"].includes(pending.result.orderCreationStatus));
  return <section className="payment-status-panel" aria-live="polite">
    <span className={`payment-status-icon ${paymentReceived ? "is-paid" : ""}`}>
      {paymentReceived ? <Check size={23} /> : <ShieldCheck size={23} />}
    </span>
    <h3>{paymentReceived ? "Payment Successfully Received!" : "Your payment is being verified."}</h3>
    <p>{pending.result.message}</p>
    {pending.result.orderId && pending.result.orderCreationStatus !== "created" &&
      <p className="payment-reference">Order reference: <strong>{pending.result.orderId}</strong></p>}
    {canCheckAgain
      ? <button className="button button-dark full-button" type="button" disabled={busy} onClick={onCheckAgain}>
        {busy
          ? "Checking securely…"
          : paymentReceived
            ? "Retry order placement"
            : "Check payment status"}
        {!busy && <ArrowRight size={15} />}
      </button>
      : <p className="payment-no-retry-note">Do not make another payment. Please contact store support with this reference.</p>}
    {canCheckAgain && <p className="payment-no-retry-note">Do not make another payment while this checkout is being confirmed.</p>}
  </section>;
}

function PaymentConfirmation({ order, onTrack }: { order: Order; onTrack: () => void }) {
  const shipping = order.shipping;
  const address = shipping
    ? [
      [shipping.address1, shipping.address2, shipping.landmark].filter(Boolean).join(", "),
      [shipping.city, shipping.state, shipping.pincode].filter(Boolean).join(", "),
      shipping.country,
    ].filter(Boolean).join(", ")
    : order.address;
  const estimate = formatCheckoutDeliveryEstimate(order.estimatedDeliveryDate || order.estimatedDeliveryDays
    ? {
      courierName: order.courierName || "",
      courierCompanyId: order.shiprocketCourierCompanyId || 0,
      amount: order.deliveryFee || 0,
      estimatedDeliveryDays: order.estimatedDeliveryDays || null,
      estimatedDeliveryDate: order.estimatedDeliveryDate || null,
    }
    : null);

  return <section className="payment-confirmation">
    <span className="payment-confirmation-icon"><Check size={26} /></span>
    <h3>Payment Successfully Received!</h3>
    <p className="payment-confirmation-message">Thank you for your order. Your order has been placed successfully.</p>
    <div className="payment-confirmation-id"><span>Order ID</span><strong>{order.id}</strong></div>
    <div className="payment-confirmation-details">
      <div><span>Payment status</span><strong>Paid</strong></div>
      <div><span>Order status</span><strong>Order Placed Successfully</strong></div>
      <div><span>Total amount paid</span><strong>{moneyExact(order.total)}</strong></div>
      <div><span>Courier partner</span><strong>{order.courierName || "To be confirmed"}</strong></div>
      <div><span>Estimated delivery</span><strong>{estimate}</strong></div>
      <div className="payment-confirmation-address"><span>Delivery address</span><strong>{address || "Address on order"}</strong></div>
    </div>
    <div className="payment-confirmation-items">
      <strong>Items in your order</strong>
      {order.items.map((item, index) => <div key={`${item.productId}-${item.size || ""}-${index}`}>
        <span>{item.name} · {item.size || "Standard"} × {item.quantity}</span>
        <strong>{moneyExact(item.price * item.quantity)}</strong>
      </div>)}
      {order.subtotal !== undefined && <div><span>Product subtotal</span><strong>{moneyExact(order.subtotal)}</strong></div>}
      <div><span>Delivery charges</span><strong>{(order.deliveryFee || 0) === 0 ? "Complimentary" : moneyExact(order.deliveryFee || 0)}</strong></div>
      {(order.gstAmount || 0) > 0 && <div><span>GST</span><strong>{moneyExact(order.gstAmount || 0)}</strong></div>}
      {(order.discountAmount || 0) > 0 && <div><span>Discount</span><strong>−{moneyExact(order.discountAmount || 0)}</strong></div>}
    </div>
    {order.notificationStatus?.shipment === "failed" &&
      <p className="payment-shipment-note">Your order is confirmed. Shipment setup is being finalized and will not require another payment.</p>}
    <button className="button button-dark full-button" type="button" onClick={onTrack}>
      Track your order <ArrowRight size={15} />
    </button>
  </section>;
}

function ProductForm({ product, onSubmit, onCancel }: { product: Product | null; onSubmit: (event: FormEvent<HTMLFormElement>) => void; onCancel: () => void }) {
  const [image, setImage] = useState(product?.image || "");
  const [imageError, setImageError] = useState("");
  const fileChanged = (event: React.ChangeEvent<HTMLInputElement>) => {
    const file = event.currentTarget.files?.[0];
    if (!file) return;
    if (!file.type.startsWith("image/")) { setImageError("Choose an image file."); return; }
    if (file.size > 5 * 1024 * 1024) { setImageError("Images must be smaller than 5 MB."); return; }
    setImageError("");
    const reader = new FileReader();
    reader.onload = () => setImage(String(reader.result));
    reader.readAsDataURL(file);
  };
  return <form className="product-form" onSubmit={onSubmit}>
    <div className="product-form-grid">
      <div className="product-form-fields">
        <label>Product name<input name="name" required defaultValue={product?.name || ""} placeholder="Mango Pickle" /></label>
        <div className="two-fields price-fields">
          <label>250g price (INR)<input name="price" type="number" step="1" min="0" required defaultValue={product?.price ?? 100} placeholder="100" /></label>
          <label>500g price (INR)<input name="price500" type="number" step="1" min="0" required defaultValue={product?.price500 ?? (product ? product.price * 2 : 200)} placeholder="200" /></label>
        </div>
        <div className="two-fields">
          <label>Category<input name="category" list="product-categories" required defaultValue={product?.category || ""} placeholder="Veg Pickles" /><datalist id="product-categories">{PRODUCT_CATEGORIES.map((item) => <option key={item} value={item} />)}</datalist></label>
          <label>Stock (packs)<input name="stock" type="number" min="0" defaultValue={product?.stock ?? 0} /></label>
        </div>
        <label>Compare-at price (INR, 250g)<input name="compareAt" type="number" step="1" min="0" defaultValue={product?.compareAt || ""} placeholder="Optional" /></label>
        <label>Description<textarea name="description" rows={3} defaultValue={product?.description || ""} placeholder="What makes this one worth keeping?" /></label>
        <label>Badge <span className="optional">(optional)</span><input name="badge" defaultValue={product?.badge || ""} placeholder="Bestseller, New, Handmade..." /></label>
      </div>
      <div className="product-form-preview">
        <span className="field-label">PRODUCT IMAGE</span>
        <div className={`image-upload ${image ? "has-image" : ""}`}>
          <input name="image" type="hidden" value={image} />
          <label className="upload-target">{image ? <img src={image} alt="Product preview" onError={() => setImageError("This image could not be previewed.")} /> : <div className="upload-prompt"><span><Plus size={17} /></span><strong>Drop an image here</strong><small>or browse from your device</small></div>}<input type="file" accept="image/*" onChange={fileChanged} /></label>
        </div>
        <label className="image-url-field">Or paste an image URL<input value={image.startsWith("data:") ? "" : image} onChange={(event) => { setImage(event.target.value); setImageError(""); }} placeholder="https://..." /></label>
        <small className="image-help">JPG, PNG, or WebP · up to 5 MB</small>
        {imageError && <span className="field-error">{imageError}</span>}
      </div>
    </div>
    <div className="product-form-footer"><button type="button" className="outline-button" onClick={onCancel}>Cancel</button><button className="button button-dark"><Check size={15} /> {product ? "Save changes" : "Add product"}</button></div>
  </form>;
}

function GoogleMark() {
  return <svg viewBox="0 0 48 48" width="18" height="18" aria-hidden="true"><path fill="#EA4335" d="M24 9.5c3.54 0 6.71 1.22 9.21 3.6l6.85-6.85C35.9 2.38 30.47 0 24 0 14.62 0 6.51 5.38 2.56 13.22l7.98 6.19C12.43 13.72 17.74 9.5 24 9.5z" transform="translate(0 5)" /><path fill="#4285F4" d="M46.98 24.55c0-1.57-.15-3.09-.38-4.55H24v9.02h12.94c-.58 2.96-2.26 5.48-4.76 7.18l7.73 6C44.42 38.01 46.98 31.9 46.98 24.55z" /><path fill="#FBBC05" d="M10.53 28.59a14.39 14.39 0 0 1 0-9.18l-7.98-6.19a23.95 23.95 0 0 0 0 21.56l7.98-6.19z" transform="translate(0 5)" /><path fill="#34A853" d="M24 48c6.48 0 11.93-2.13 15.91-5.8l-7.73-6c-2.14 1.45-4.89 2.3-8.18 2.3-6.26 0-11.57-4.22-13.47-9.91l-7.98 6.19C6.51 42.62 14.62 48 24 48z" transform="translate(0 -5)" /></svg>;
}

export default App;
