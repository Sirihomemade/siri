import { useEffect, useMemo, useRef, useState, type CSSProperties, type FormEvent, type ReactNode } from "react";
import {
  ArrowDown, ArrowRight, ArrowUpRight, Box, Check, ChevronDown, ChevronLeft,
  ChevronRight, CircleHelp, CreditCard, Filter, Heart, LayoutDashboard,
  LogOut, Mail, Menu, MessageCircle, Minus, Package, Pencil, PhoneCall, Plus, Search, Send, Settings, ShieldCheck,
  ShoppingBag, SlidersHorizontal, Sparkles, Star, UserRound, Users, X,
} from "lucide-react";
import { apiUrl, request } from "./api-client";
import {
  createUserWithEmailAndPassword,
  onAuthStateChanged,
  sendEmailVerification,
  signInWithEmailAndPassword,
  signInWithPopup,
  signOut,
  updateProfile,
} from "firebase/auth";
import { firebaseAuth, firebaseAuthConfigured, googleAuthProvider } from "./firebase";

type Product = {
  id: string; name: string; category: string; price: number; price500: number; compareAt: number | null;
  image: string; description: string; stock: number; rating: number; badge: string;
};
type Customer = { id: string; name: string; email: string; phone?: string; address?: string; createdAt?: string; role?: string };
type PackSize = "250g" | "500g";
type OrderItem = { productId: string; name: string; size?: PackSize; price: number; image: string; quantity: number };
type TrackingEvent = { eventId?: string; status: string; location?: string; description?: string; occurredAt: string };
type Order = {
  id: string; customer: string; email: string; address: string; items: OrderItem[];
  total: number; status: string; createdAt: string; paymentId?: string;
  shipping?: CheckoutDetails; shiprocketOrderId?: string; shiprocketShipmentId?: string;
  shiprocketChannelOrderId?: string; shiprocketStatus?: string; pickupRequested?: boolean;
  awbCode?: string; trackingUrl?: string; courierName?: string; trackingHistory?: TrackingEvent[];
  notificationStatus?: NotificationStatus;
};
type CheckoutDetails = {
  firstName: string; lastName: string; email: string; phone: string;
  address1: string; address2: string; landmark: string; city: string;
  state: string; country: string; pincode: string;
};
type User = Customer;
type CartLine = { product: Product; size: PackSize; quantity: number };
type Page = "shop" | "tracking" | "dashboard" | "products" | "orders" | "customers";
type Modal = "account" | "cart" | "checkout" | "product" | "add-to-bag" | "contact" | null;
type CartFlight = { image: string; left: number; top: number; width: number; height: number; deltaX: number; deltaY: number };
type CartFlightStyle = CSSProperties & { "--fly-x": string; "--fly-y": string };
type NotificationStatus = { shipment: "created" | "not_configured" | "failed"; emails: { customer: string; admin: string } };
type RazorpayPaymentResponse = { razorpay_order_id: string; razorpay_payment_id: string; razorpay_signature: string };
type PaymentOverview = {
  counts: { paid: number; failed: number; pending: number; refunded: number };
  recent: Array<{ receipt: string; orderId?: string; status: string; total: number; createdAt: string; failureAttempts: number }>;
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
const PUBLIC_SUPPORT_EMAIL = String(import.meta.env.VITE_PUBLIC_SUPPORT_EMAIL || "").trim();
const PUBLIC_WHATSAPP_NUMBER = String(import.meta.env.VITE_PUBLIC_WHATSAPP_NUMBER || "").replace(/\D/g, "");

const FREE_SHIPPING_THRESHOLD = 999;
const PRODUCT_SEARCH_VISITOR_KEY = "northstar-search-visitor";
const money = (value: number) => new Intl.NumberFormat("en-IN", { style: "currency", currency: "INR", maximumFractionDigits: 0 }).format(value);
const imageFallback = "https://images.unsplash.com/photo-1490312278390-ab64016e0aa9?auto=format&fit=crop&w=900&q=80";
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
  if (path === "/story") return { page: "shop", section: "story" };
  if (path === "/track-order") return { page: "tracking" };
  if (path === "/account") return { page: "shop", modal: "account" };
  if (path === "/cart") return { page: "shop", modal: "cart" };
  if (path === "/checkout") return { page: "shop", modal: "checkout" };
  if (path === "/crm/login") return { page: "dashboard", modal: "account" };
  if (path === "/crm") return { page: "dashboard" };
  if (path === "/crm/products") return { page: "products" };
  if (path === "/crm/orders") return { page: "orders" };
  if (path === "/crm/customers") return { page: "customers" };
  return { page: "shop", section: "home" };
}

const isOverlayRoute = (pathname: string) =>
  pathname === "/account" || pathname === "/cart" || pathname === "/checkout" ||
  pathname === "/crm/login" || pathname.startsWith("/product/");

function BrandLogo({ variant = "dark", className = "" }: { variant?: "dark" | "light"; className?: string }) {
  const source = variant === "light" ? "/siris-home-foods-logo-light.svg" : "/siris-home-foods-logo.svg";
  return <img className={`brand-logo ${className}`} src={source} alt="Siri's Home Foods" />;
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
  const returnPathRef = useRef(
    route.productSlug ? "/products" : page !== "shop" && page !== "tracking" ? "/crm" : "/home",
  );
  const [products, setProducts] = useState<Product[]>([]);
  const [orders, setOrders] = useState<Order[]>([]);
  const [customers, setCustomers] = useState<Customer[]>([]);
  const [paymentOverview, setPaymentOverview] = useState<PaymentOverview | null>(null);
  const [productSearchAnalytics, setProductSearchAnalytics] = useState<ProductSearchAnalytics | null>(null);
  const [user, setUser] = useState<User | null>(null);
  const [favorites, setFavorites] = useState<string[]>(() => {
    try { return JSON.parse(localStorage.getItem("northstar-favorites") || "[]") as string[]; }
    catch { return []; }
  });
  const [checkoutBusy, setCheckoutBusy] = useState(false);
  const [cart, setCart] = useState<CartLine[]>(() => {
    try {
      const saved = JSON.parse(localStorage.getItem("northstar-cart") || "[]") as Array<CartLine & { size?: PackSize }>;
      return saved.map((line) => ({ ...line, size: line.size === "500g" ? "500g" : "250g" }));
    } catch { return []; }
  });
  const [mobileNavOpen, setMobileNavOpen] = useState(false);
  const [footerVisible, setFooterVisible] = useState(false);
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
  const [orderSearch, setOrderSearch] = useState("");
  const [orderIdSearch, setOrderIdSearch] = useState("");
  const [orderResults, setOrderResults] = useState<Order[] | null>(null);
  const [loading, setLoading] = useState(true);
  const [catalogLoaded, setCatalogLoaded] = useState(false);
  const [shippingPendingId, setShippingPendingId] = useState<string | null>(null);
  const [trackingPendingId, setTrackingPendingId] = useState<string | null>(null);
  const [searchAnalyticsLoading, setSearchAnalyticsLoading] = useState(false);

  const refresh = async (viewer: User | null = user) => {
    const nextProducts = await request<Product[]>("/products");
    let nextOrders: Order[] = [];
    let nextCustomers: Customer[] = [];
    let nextPaymentOverview: PaymentOverview | null = null;
    let nextProductSearchAnalytics: ProductSearchAnalytics | null = null;
    if (viewer?.role === "admin") {
      [nextOrders, nextCustomers, nextPaymentOverview, nextProductSearchAnalytics] = await Promise.all([
        request<Order[]>("/orders"),
        request<Customer[]>("/customers"),
        request<PaymentOverview>("/crm/payment-overview"),
        request<ProductSearchAnalytics>("/crm/search-analytics"),
      ]);
    }
    setProducts(nextProducts);
    setOrders(nextOrders);
    setCustomers(nextCustomers);
    setPaymentOverview(nextPaymentOverview);
    setProductSearchAnalytics(nextProductSearchAnalytics);
    setCatalogLoaded(true);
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
    if (firebaseAuthConfigured && firebaseAuth) {
      return onAuthStateChanged(firebaseAuth, (currentUser) => {
        if (!currentUser) {
          setUser(null);
          return;
        }
        request<User>("/auth/me").then((nextUser) => {
          setUser(nextUser);
          if (nextUser.role === "admin") return refresh(nextUser);
          return undefined;
        }).catch((error: Error) => setToast(error.message));
      });
    }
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
  useEffect(() => {
    if (page !== "shop") { setFooterVisible(false); return; }
    const footer = document.getElementById("store-footer");
    if (!footer) return;
    const observer = new IntersectionObserver(([entry]) => setFooterVisible(entry.isIntersecting), { threshold: 0.05 });
    observer.observe(footer);
    return () => observer.disconnect();
  }, [page]);

  const categories = useMemo(() => ["All", ...new Set([...PRODUCT_CATEGORIES, ...products.map((product) => product.category)])], [products]);
  const visibleProducts = useMemo(() => products.filter((product) =>
    (category === "All" || product.category === category) &&
    `${product.name} ${product.category}`.toLowerCase().includes(query.toLowerCase()),
  ), [products, category, query]);
  const cartCount = cart.reduce((total, line) => total + line.quantity, 0);
  const subtotal = cart.reduce((total, line) => total + packPrice(line.product, line.size) * line.quantity, 0);
  const notify = (message: string) => setToast(message);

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
  const closeRouteModal = () => {
    if (window.history.state?.appOverlayRoute) {
      window.history.back();
      return;
    }
    navigateTo(returnPathRef.current);
  };

  useEffect(() => {
    if (window.location.pathname === "/" && pathname === "/home") {
      window.history.replaceState({ appRoute: true }, "", "/home");
    }
    const handlePopState = () => setPathname(window.location.pathname);
    window.addEventListener("popstate", handlePopState);
    return () => window.removeEventListener("popstate", handlePopState);
  }, []);
  useEffect(() => {
    setMobileNavOpen(false);
    if (route.productSlug) {
      setCategory("All");
      if (!catalogLoaded) return;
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
    } else {
      setCategory(route.category || "All");
      setSelectedProduct(null);
      setModal(route.modal || null);
    }
    if (route.section) {
      const section = route.section;
      const timer = window.setTimeout(() => {
        document.getElementById(section)?.scrollIntoView({ behavior: "smooth", block: "start" });
      }, 0);
      return () => window.clearTimeout(timer);
    }
    window.scrollTo({ top: 0, behavior: "smooth" });
  }, [pathname, route.productSlug, route.category, route.modal, route.section, catalogLoaded, products]);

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
  const addToCart = (product: Product, size: PackSize, quantity: number) => {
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
    if (addSource && bag instanceof HTMLElement) {
      const rect = bag.getBoundingClientRect();
      setCartFlight({
        image: product.image || imageFallback, ...addSource,
        deltaX: rect.left + rect.width / 2 - (addSource.left + addSource.width / 2),
        deltaY: rect.top + rect.height / 2 - (addSource.top + addSource.height / 2),
      });
    }
    setModal(null);
    setSelectedProduct(null);
    setAddSource(null);
    notify(`${acceptedQuantity} × ${product.name} (${size}) added to your bag`);
    closeRouteModal();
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
      document.getElementById(section)?.scrollIntoView({ behavior: "smooth", block: "start" });
      if (focusSearch) document.getElementById("product-search")?.focus({ preventScroll: true });
    }, wait);
  };
  const goToCategory = (item: string) => {
    navigateTo(item === "All" ? "/products" : `/products/${slugify(item)}`);
  };
  const openTracking = () => {
    setOrderSearch(user?.email || "");
    navigateTo("/track-order");
  };
  const openContact = () => {
    setMobileNavOpen(false);
    setModal("contact");
  };
  const openAccount = () => navigateTo(page === "shop" || page === "tracking" ? "/account" : "/crm/login");
  const openCart = () => navigateTo("/cart");
  const openCheckout = () => navigateTo("/checkout");
  const logout = async () => {
    let message = "You have been signed out.";
    try {
      if (firebaseAuthConfigured && firebaseAuth) await signOut(firebaseAuth);
      else await request("/auth/logout", { method: "POST" });
    }
    catch (error) {
      if (firebaseAuthConfigured) {
        notify(`Could not sign out: ${(error as Error).message}`);
        return;
      }
      message = `Signed out locally, but server logout failed: ${(error as Error).message}`;
    }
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
      if (editingProduct) await request<Product>(`/products/${editingProduct.id}`, { method: "PUT", body: JSON.stringify(payload) });
      else await request<Product>("/products", { method: "POST", body: JSON.stringify(payload) });
      await refresh();
      setModal(null);
      setEditingProduct(null);
      notify(editingProduct ? "Product updated" : "Product added to your collection");
    } catch (error) { notify((error as Error).message); }
  };

  const deleteProduct = async (product: Product) => {
    if (!window.confirm(`Remove "${product.name}" from the catalog?`)) return;
    try {
      await request(`/products/${product.id}`, { method: "DELETE" });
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
      const shipment = await request<Pick<Order, "shiprocketOrderId" | "shiprocketShipmentId" | "shiprocketChannelOrderId" | "awbCode" | "trackingUrl" | "courierName" | "pickupRequested" | "trackingHistory">>(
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
      else if (identifier && found.length === 1 && found[0].awbCode) await refreshTracking(found[0]);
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

  const checkout = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (!cart.length || checkoutBusy) return;
    const form = new FormData(event.currentTarget);
    const shipping: CheckoutDetails = {
      firstName: String(form.get("firstName") || "").trim(),
      lastName: String(form.get("lastName") || "").trim(),
      email: String(form.get("email") || "").trim(),
      phone: String(form.get("phone") || "").trim(),
      address1: String(form.get("address1") || "").trim(),
      address2: String(form.get("address2") || "").trim(),
      landmark: String(form.get("landmark") || "").trim(),
      city: String(form.get("city") || "").trim(),
      state: String(form.get("state") || "").trim(),
      country: String(form.get("country") || "").trim(),
      pincode: String(form.get("pincode") || "").trim(),
    };
    setCheckoutBusy(true);
    try {
      const checkoutOrder = await request<{
        keyId: string; razorpayOrderId: string; amount: number; currency: string; name: string; description: string;
      }>("/payments/razorpay/orders", {
        method: "POST",
        body: JSON.stringify({
          shipping,
          items: cart.map((line) => ({ productId: line.product.id, size: line.size, quantity: line.quantity })),
        }),
      });
      await loadRazorpay();
      if (!window.Razorpay) throw new Error("Razorpay checkout is unavailable. Please try again.");
      const order = await new Promise<Order>((resolve, reject) => {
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
            try {
              const verifiedOrder = await request<Order>("/payments/razorpay/verify", {
                method: "POST",
                body: JSON.stringify({
                  razorpayOrderId: payment.razorpay_order_id,
                  razorpayPaymentId: payment.razorpay_payment_id,
                  razorpaySignature: payment.razorpay_signature,
                }),
              });
              if (!finished) {
                finished = true;
                resolve(verifiedOrder);
              }
            } catch (error) {
              fail(error as Error);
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
          fail(new Error(payment.error?.description || "Payment could not be completed. Please try again."));
        });
        razorpay.open();
      });
      setCart([]);
      setModal(null);
      setOrders((current) => [order, ...current]);
      setOrderSearch(order.email);
      setOrderResults([order]);
      if (user?.role === "admin") refresh(user).catch((error: Error) => setToast(error.message));
      navigateTo("/track-order");
      const notification = order.notificationStatus;
      if (notification?.shipment !== "created") {
        notify(`Order confirmed — ${order.id}. Shipment creation needs attention.`);
      } else if (notification.emails.customer !== "sent") {
        notify(`Order confirmed — ${order.id}. Email delivery needs configuration.`);
      } else {
        notify(`Order confirmed — ${order.id}. Tracking details emailed.`);
      }
    } catch (error) { notify((error as Error).message); }
    finally { setCheckoutBusy(false); }
  };

  const toggleFavorite = (productId: string) => setFavorites((current) =>
    current.includes(productId) ? current.filter((id) => id !== productId) : [...current, productId],
  );

  const accountSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    const form = new FormData(event.currentTarget);
    const mode = String(form.get("mode"));
    const username = String(form.get("username") || "").trim();
    const email = String(form.get("email") || username).trim().toLowerCase();
    const password = String(form.get("password") || "");
    const confirmPassword = String(form.get("confirmPassword") || "");
    const adminSetupKey = String(form.get("adminSetupKey") || "");
    const payload = mode === "signup" ? {
      firstName: String(form.get("firstName") || ""),
      lastName: String(form.get("lastName") || ""),
      email: String(form.get("email") || ""),
      phone: String(form.get("phone") || ""),
      password,
      confirmPassword,
    } : username ? {
      username,
      password,
    } : {
      email: String(form.get("email") || ""),
      password,
      adminSetupKey: String(form.get("adminSetupKey") || ""),
    };
    if (mode === "signup" && password !== confirmPassword) {
      notify("Passwords do not match.");
      return;
    }
    try {
      if (firebaseAuthConfigured && firebaseAuth) {
        if (mode === "signup") {
          const firstName = String(form.get("firstName") || "").trim();
          const lastName = String(form.get("lastName") || "").trim();
          const phone = String(form.get("phone") || "").trim();
          const credential = await createUserWithEmailAndPassword(firebaseAuth, email, password);
          await updateProfile(credential.user, { displayName: `${firstName} ${lastName}` });
          await sendEmailVerification(credential.user);
          let result: { customer: User };
          try {
            result = await request<{ customer: User }>("/auth/register", {
              method: "POST",
              body: JSON.stringify({ firstName, lastName, email, phone }),
            });
          } catch (error) {
            await signOut(firebaseAuth);
            if ((error as Error).message.includes("Verify your email address")) {
              throw new Error("We sent a verification link. Verify your email, then sign in to link your previous account.");
            }
            throw error;
          }
          setUser(result.customer);
          await refresh(result.customer);
          closeRouteModal();
          notify("Account created. Please verify your email address.");
          return;
        }
        if (adminSetupKey) {
          await request<{ customer: User }>("/auth/admin/bootstrap", {
            method: "POST",
            body: JSON.stringify({
              bootstrapKey: adminSetupKey,
              email,
              name: String(form.get("name") || email.split("@")[0]),
              password,
              confirmPassword: password,
            }),
          });
        }
        await signInWithEmailAndPassword(firebaseAuth, email, password);
        const customer = await request<User>("/auth/me");
        setUser(customer);
        await refresh(customer);
        closeRouteModal();
        notify(`Welcome${customer.name ? `, ${customer.name.split(" ")[0]}` : ""}!`);
        return;
      }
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

  const googleSignIn = async () => {
    if (firebaseAuthConfigured && firebaseAuth) {
      await signInWithPopup(firebaseAuth, googleAuthProvider);
      const customer = await request<User>("/auth/me");
      setUser(customer);
      await refresh(customer);
      closeRouteModal();
      notify("Welcome! You’re signed in with Google.");
      return;
    }
    const config = await request<{ configured: boolean }>("/auth/google/config");
    if (!config.configured) {
      notify("Google sign-in needs GOOGLE_CLIENT_ID and GOOGLE_CLIENT_SECRET in the API environment.");
      return;
    }
    window.location.assign(apiUrl("/auth/google"));
  };

  return (
    <>
      <div className="announcement"><Sparkles size={13} /> Traditional sweets & pickles, made with care <span className="announcement-divider">·</span> Complimentary shipping over {money(FREE_SHIPPING_THRESHOLD)} <ArrowRight size={13} /></div>
      {page === "shop" || page === "tracking" ? (
        <StoreHeader cartCount={cartCount} cartFlying={Boolean(cartFlight)} user={user} products={products} loading={loading} categories={categories.filter((item) => item !== "All")} query={query} onQueryChange={setQuery} onMenu={() => setMobileNavOpen(true)} onHome={() => goToSection("home")} onProducts={() => goToSection("collection")} onProduct={(product) => navigateTo(`/product/${slugify(product.name)}`)} onStory={() => goToSection("story")} onSearch={() => goToSection("collection", true)} onCart={openCart} onAccount={openAccount} onContact={openContact} />
      ) : (
        <AdminHeader onStore={() => openAdmin("shop")} user={user} onAccount={openAccount} />
      )}
      {mobileNavOpen && <MobileNavigation categories={categories.filter((item) => item !== "All")} products={products} loading={loading} onClose={() => setMobileNavOpen(false)} onHome={() => goToSection("home")} onProducts={() => goToSection("collection")} onCategory={goToCategory} onProduct={(product) => navigateTo(`/product/${slugify(product.name)}`)} onStory={() => goToSection("story")} onSearch={() => goToSection("collection", true)} onTrack={openTracking} onAccount={openAccount} onContact={openContact} />}
      {page === "shop" ? (
        <main className="storefront" id="home">
          <section className="collection section-wrap" id="collection">
            <div className="section-heading">
              <div><span className="eyebrow"><span className="eyebrow-line" /> THE GOOD STUFF</span><h2>Find your <em>everyday.</em></h2></div>
              <div className="collection-tools">
                <div className="search-field"><Search size={16} /><input id="product-search" aria-label="Search products" placeholder="Find something lovely" value={query} onChange={(event) => setQuery(event.target.value)} /><kbd>Ctrl/⌘ K</kbd></div>
                <button className="filter-button" aria-label="Product filters"><SlidersHorizontal size={17} /></button>
              </div>
            </div>
            <div className="category-row">
              {categories.map((item) => <button key={item} className={`category-chip ${category === item ? "active" : ""}`} onClick={() => goToCategory(item)}>{item}</button>)}
              <span className="product-count">{visibleProducts.length} pieces</span>
              <button className="sort-link">Sort: Featured <ChevronDown size={14} /></button>
            </div>
            {loading ? <div className="loading-state"><div className="spinner" /> Gathering the good stuff...</div> : (
              <div className="product-grid">
                {visibleProducts.map((product, index) => <ProductCard key={product.id} product={product} index={index} favorite={favorites.includes(product.id)} onFavorite={() => toggleFavorite(product.id)} onAdd={(source) => openProductOptions(product, source)} onOpen={(source) => openProductOptions(product, source)} />)}
                {!visibleProducts.length && <div className="empty-products">Nothing found just yet. Try another search.</div>}
              </div>
            )}
            <div className="collection-footer"><span>Good things take time. Here are {products.length} to start with.</span><button className="text-button" onClick={() => { setQuery(""); goToCategory("All"); }}>See everything <ArrowRight size={15} /></button></div>
          </section>

          <section className="quote-band" id="story"><blockquote>“Familiar flavours, made for sharing.”</blockquote><span>TRADITIONAL RECIPES · MADE WITH CARE</span></section>
          <StoreFooter onHome={() => goToSection("home")} onProducts={() => goToSection("collection")} onStory={() => goToSection("story")} onTrack={openTracking} onAccount={openAccount} onAdmin={() => openAdmin("dashboard")} />
        </main>
      ) : page === "tracking" ? null : (
        <AdminPanel page={page} user={user} products={products} orders={orders} customers={customers} paymentOverview={paymentOverview} productSearchAnalytics={productSearchAnalytics} searchAnalyticsLoading={searchAnalyticsLoading} onRefreshSearchAnalytics={refreshProductSearchAnalytics} onAccount={openAccount} onNavigate={openAdmin} onNewProduct={() => { setEditingProduct(null); setModal("product"); }} onEditProduct={(product) => { setEditingProduct(product); setModal("product"); }} onDeleteProduct={deleteProduct} onUpdateOrder={updateOrder} onShiprocket={createShipment} shippingPendingId={shippingPendingId} />
      )}
      {modal === "cart" && <CartDrawer cart={cart} subtotal={subtotal} onClose={closeRouteModal} onQuantity={changeQuantity} onCheckout={openCheckout} />}
      {modal === "checkout" && <ModalShell title="A good choice." onClose={() => { if (!checkoutBusy) closeRouteModal(); }}><CheckoutForm user={user} busy={checkoutBusy} onSubmit={checkout} /></ModalShell>}
      {modal === "contact" && <ModalShell title="We’re here to help." onClose={() => setModal(null)}><ContactDetails /></ModalShell>}
      {modal === "account" && <ModalShell title={user ? `Hello, ${user.name.split(" ")[0]}.` : page !== "shop" && page !== "tracking" ? "CRM sign in." : "Come on in."} onClose={closeRouteModal}><AccountForm user={user} onSubmit={accountSubmit} onLogout={logout} onGoogleSignIn={googleSignIn} notify={notify} defaultMode={page === "shop" ? "signup" : "login"} crmMode={page !== "shop" && page !== "tracking"} /></ModalShell>}
      {modal === "product" && <ModalShell title={editingProduct ? "Make it yours." : "A new good thing."} onClose={() => { setModal(null); setEditingProduct(null); }} wide><ProductForm product={editingProduct} onSubmit={saveProduct} onCancel={() => { setModal(null); setEditingProduct(null); }} /></ModalShell>}
      {modal === "add-to-bag" && selectedProduct && <ModalShell title={selectedProduct.name} onClose={closeRouteModal}><ProductOptions product={selectedProduct} size={selectedSize} quantity={selectedQuantity} available={Math.max(0, selectedProduct.stock - cart.filter((line) => line.product.id === selectedProduct.id).reduce((total, line) => total + line.quantity, 0))} onSizeChange={setSelectedSize} onQuantityChange={setSelectedQuantity} onAdd={() => addToCart(selectedProduct, selectedSize, selectedQuantity)} /></ModalShell>}
      {cartFlight && <div className="bag-flight" aria-hidden="true" onAnimationEnd={() => setCartFlight(null)} style={{ left: cartFlight.left, top: cartFlight.top, width: cartFlight.width, height: cartFlight.height, "--fly-x": `${cartFlight.deltaX}px`, "--fly-y": `${cartFlight.deltaY}px` } as CartFlightStyle}><img src={cartFlight.image} alt="" /></div>}
      {toast && <div className="toast"><span className="toast-check"><Check size={14} /></span>{toast}</div>}
      {page === "shop" && !footerVisible && <button className="floating-track" onClick={openTracking}><Package size={16} /> Track an order</button>}
      {page === "tracking" && <div className="tracking-content"><button className="back-store" onClick={() => openAdmin("shop")}><ChevronLeft size={15} /> Back to the store</button><div className="tracking-card"><span className="eyebrow"><span className="eyebrow-line" /> GOOD THINGS ARE ON THEIR WAY</span><h2>Track your <em>order.</em></h2><p>Sign in to see your orders, or use your confirmation email and order number or AWB to look up a guest order.</p><form className="tracking-form" onSubmit={trackOrders}><input required type="email" placeholder="you@example.com" value={user?.email || orderSearch} onChange={(event) => setOrderSearch(event.target.value)} disabled={Boolean(user)} /><input required={!user} placeholder="Order number or tracking/AWB ID" value={orderIdSearch} onChange={(event) => setOrderIdSearch(event.target.value)} /><button className="button button-dark">Find my order <ArrowRight size={15} /></button></form>{orderResults && <OrderList orders={orderResults} compact onRefreshTracking={refreshTracking} trackingPendingId={trackingPendingId} />}</div></div>}
      {(page === "shop" || page === "tracking") && <SupportChat user={user} />}
    </>
  );
}

function StoreHeader({ cartCount, cartFlying, user, products, loading, categories, query, onQueryChange, onMenu, onHome, onProducts, onProduct, onStory, onSearch, onCart, onAccount, onContact }: { cartCount: number; cartFlying: boolean; user: User | null; products: Product[]; loading: boolean; categories: string[]; query: string; onQueryChange: (value: string) => void; onMenu: () => void; onHome: () => void; onProducts: () => void; onProduct: (product: Product) => void; onStory: () => void; onSearch: () => void; onCart: () => void; onAccount: () => void; onContact: () => void }) {
  const [productsOpen, setProductsOpen] = useState(false);
  const [activeCategory, setActiveCategory] = useState<string | null>(null);
  const productsTriggerRef = useRef<HTMLButtonElement>(null);
  const productsBackRef = useRef<HTMLButtonElement>(null);
  const categoryProducts = activeCategory ? products.filter((product) => product.category === activeCategory) : [];
  const closeProductsMenu = () => { setProductsOpen(false); setActiveCategory(null); };
  useEffect(() => {
    if (productsOpen && activeCategory) productsBackRef.current?.focus();
  }, [productsOpen, activeCategory]);
  return <header className="store-header">
    <button className="mobile-menu" aria-label="Open shopping menu" onClick={onMenu}><Menu size={19} /><span>Menu</span></button>
    <nav className="header-side header-nav" aria-label="Main navigation">
      <button onClick={onHome}>Home</button>
      <div className="products-nav" onBlur={(event) => { if (!event.currentTarget.contains(event.relatedTarget as Node | null)) closeProductsMenu(); }} onKeyDown={(event) => {
        if (event.key !== "Escape") return;
        event.preventDefault();
        event.stopPropagation();
        if (activeCategory) setActiveCategory(null);
        else closeProductsMenu();
        productsTriggerRef.current?.focus();
      }}>
        <button ref={productsTriggerRef} className={productsOpen ? "open" : ""} aria-expanded={productsOpen} aria-controls="products-menu" onClick={() => { if (productsOpen) closeProductsMenu(); else { setActiveCategory(null); setProductsOpen(true); } }}>Products <ChevronDown size={13} /></button>
        {productsOpen && <div className="products-menu" id="products-menu">
          <div className="products-menu-heading"><span className="products-menu-title">{activeCategory ? `SHOP ${activeCategory.toUpperCase()}` : "SHOP BY CATEGORY"}</span><button className="products-menu-all" onClick={() => { closeProductsMenu(); onProducts(); }}>All products <ArrowRight size={13} /></button></div>
          <div className="products-menu-content" aria-live="polite">
            {activeCategory ? <div className="products-menu-items" key={activeCategory}>
              <button ref={productsBackRef} type="button" className="products-menu-back" aria-label="Back to product categories" onClick={() => { setActiveCategory(null); productsTriggerRef.current?.focus(); }}><ChevronLeft size={13} /> All categories</button>
              <div className="products-menu-list-heading"><strong>{activeCategory}</strong><span>{categoryProducts.length} {categoryProducts.length === 1 ? "item" : "items"}</span></div>
              {categoryProducts.length ? categoryProducts.map((product) => <button type="button" className="products-menu-item" key={product.id} onClick={() => { closeProductsMenu(); onProduct(product); }}>
                <span><b>{product.name}</b><small>From {money(product.price)}</small></span>
                <ArrowUpRight size={13} />
              </button>) : <span className="products-menu-empty">{loading ? "Loading products…" : "No products in this category yet."}</span>}
            </div> : <div className="products-menu-categories" role="group" aria-label="Product categories">
              {categories.map((item) => <button type="button" key={item} onClick={() => setActiveCategory(item)}>
                <span><b>{item}</b><small>{products.filter((product) => product.category === item).length} products</small></span><ChevronRight size={13} />
              </button>)}
            </div>}
          </div>
        </div>}
      </div>
      <button onClick={onStory}>Our story</button>
      <button className="contact-nav-link" onClick={onContact}>Contact</button>
    </nav>
    <button className="wordmark" onClick={onHome} aria-label="Siri's Home Foods home"><BrandLogo variant="light" className="store-brand-logo" /></button>
    <div className="header-side header-actions">
      <form className="header-search-field" onSubmit={(event) => { event.preventDefault(); onSearch(); }}><Search size={15} /><input aria-label="Search products" placeholder="Search products" value={query} onChange={(event) => onQueryChange(event.target.value)} /><button type="submit" aria-label="Show search results"><ArrowRight size={14} /></button></form>
      <button className="header-search-button" onClick={onSearch} aria-label="Search products"><Search size={18} /></button>
      <button className="account-button" aria-label="My account" onClick={onAccount}><UserRound size={18} /><span className="account-label">{user ? user.name.split(" ")[0] : "Account"}</span></button>
      <button className={`bag-button ${cartFlying ? "bag-pulse" : ""}`} onClick={onCart} aria-label={`Shopping bag, ${cartCount} items`}><ShoppingBag size={18} /><span>Bag</span><span className="bag-count">{cartCount}</span></button>
    </div>
  </header>;
}

function AdminHeader({ onStore, user, onAccount }: { onStore: () => void; user: User | null; onAccount: () => void }) {
  return <header className="admin-topbar"><button className="admin-logo" onClick={onStore}><BrandLogo className="admin-brand-logo" /><span className="studio-badge">CRM</span></button><div className="admin-top-actions"><span className="live-status"><span /> Store is live</span><button className="icon-button" aria-label="Help"><CircleHelp size={18} /></button><button className="avatar-button" onClick={onAccount}>{user?.name?.slice(0, 1).toUpperCase() || "A"}</button></div></header>;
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
      <div className="mobile-nav-top"><span className="wordmark"><BrandLogo className="mobile-brand-logo" /></span><button className="close-button" onClick={onClose} aria-label="Close menu"><X size={19} /></button></div>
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

function StoreFooter({ onHome, onProducts, onStory, onTrack, onAccount, onAdmin }: { onHome: () => void; onProducts: () => void; onStory: () => void; onTrack: () => void; onAccount: () => void; onAdmin: () => void }) {
  return <footer className="store-footer" id="store-footer">
    <div className="footer-simple-row"><button className="footer-simple-brand" onClick={onHome} aria-label="Siri's Home Foods home"><BrandLogo variant="light" className="footer-brand-logo" /></button><nav aria-label="Footer navigation"><button onClick={onHome}>Home</button><button onClick={onProducts}>Products</button><button onClick={onStory}>Our story</button><button onClick={onTrack}>Track order</button><button onClick={onAccount}>My account</button><button className="footer-crm-link" onClick={onAdmin}>CRM</button></nav><span className="footer-simple-copy">© {new Date().getFullYear()} Siri's Home Foods</span></div>
  </footer>;
}

function ProductCard({ product, index, favorite, onFavorite, onAdd, onOpen }: { product: Product; index: number; favorite: boolean; onFavorite: () => void; onAdd: (source: HTMLElement) => void; onOpen: (source: HTMLElement) => void }) {
  return <article className="product-card" style={{ animationDelay: `${index * 70}ms` }}>
    <div className="product-visual">
      <button type="button" className="product-image" onClick={(event) => onOpen(event.currentTarget)} aria-label={`Choose a pack size for ${product.name}`}>
        <img src={product.image || imageFallback} alt={product.name} loading="lazy" onError={(event) => { event.currentTarget.src = imageFallback; }} />
        {product.badge && <span className="product-badge">{product.badge}</span>}
        <span className="quick-add"><Plus size={15} /> Choose pack size</span>
      </button>
      <button type="button" className={`wishlist ${favorite ? "is-favorite" : ""}`} aria-label={favorite ? `Remove ${product.name} from favorites` : `Add ${product.name} to favorites`} aria-pressed={favorite} onClick={onFavorite}>
        <Heart size={16} fill={favorite ? "currentColor" : "none"} />
      </button>
    </div>
    <div className="product-meta"><div><span className="product-category">{product.category}</span><h3>{product.name}</h3></div><div className="product-price"><span>From {money(product.price)}</span><small>250g · {money(product.price)} / 500g · {money(product.price500)}</small>{product.compareAt && <del>{money(product.compareAt)}</del>}</div></div>
    <div className="product-bottom"><span className="rating"><Star size={12} fill="currentColor" /> {product.rating.toFixed(1)} <span>({product.stock + 8})</span></span><button className="add-link" onClick={(event) => onAdd(event.currentTarget)}>Choose size <ArrowUpRight size={13} /></button></div>
  </article>;
}

function AdminPanel({ page, user, products, orders, customers, paymentOverview, productSearchAnalytics, searchAnalyticsLoading, onRefreshSearchAnalytics, onAccount, onNavigate, onNewProduct, onEditProduct, onDeleteProduct, onUpdateOrder, onShiprocket, shippingPendingId }: { page: Page; user: User | null; products: Product[]; orders: Order[]; customers: Customer[]; paymentOverview: PaymentOverview | null; productSearchAnalytics: ProductSearchAnalytics | null; searchAnalyticsLoading: boolean; onRefreshSearchAnalytics: () => void; onAccount: () => void; onNavigate: (page: Page) => void; onNewProduct: () => void; onEditProduct: (product: Product) => void; onDeleteProduct: (product: Product) => void; onUpdateOrder: (order: Order, status: string) => void; onShiprocket: (order: Order) => void; shippingPendingId: string | null }) {
  const isAdmin = user?.role === "admin";
  const revenue = orders.filter((order) => order.status !== "Cancelled").reduce((total, order) => total + order.total, 0);
  const nav = [{ id: "dashboard" as const, label: "Overview", icon: LayoutDashboard }, { id: "orders" as const, label: "Orders", icon: Package, count: orders.filter((order) => order.status === "Processing").length }, { id: "products" as const, label: "Products", icon: Box }, { id: "customers" as const, label: "Customers", icon: Users }];
  const title = page === "dashboard" ? "Good morning, CRM." : page[0].toUpperCase() + page.slice(1);
  return <div className="admin-layout">
    <aside className="admin-sidebar">
      <div className="sidebar-store"><BrandLogo variant="light" className="sidebar-brand-logo" /><ChevronDown size={14} /></div>
      <div className="sidebar-label">WORKSPACE</div>
      <nav>{nav.map(({ id, label, icon: Icon, count }) => <button key={id} onClick={() => onNavigate(id)} className={`sidebar-link ${page === id ? "selected" : ""}`}><Icon size={17} />{label}{count ? <span className="sidebar-count">{count}</span> : null}</button>)}</nav>
      <div className="sidebar-bottom"><button className="sidebar-link"><Settings size={17} /> Settings</button><div className="sidebar-help"><div className="help-orb"><CircleHelp size={17} /></div><strong>Need a hand?</strong><p>We’re here to help you make it happen.</p><button>Visit our help center <ArrowUpRight size={12} /></button></div><div className="sidebar-profile"><div className="profile-pic">{user?.name?.slice(0, 1).toUpperCase() || "A"}</div><span><strong>{user?.name || "CRM Admin"}</strong><small>{user?.email || "Store administrator"}</small></span><ChevronDown size={14} /></div></div>
    </aside>
    <main className="admin-main"><div className="admin-page-heading"><div><div className="breadcrumb">Workspace <ChevronRight size={12} /> <span>{page === "dashboard" ? "Overview" : title}</span></div><h1>{title}</h1><p>{page === "dashboard" ? "Here’s what’s happening with your store today." : page === "products" ? "Create, update, and curate your collection." : page === "orders" ? "Keep every delivery moving in the right direction." : page === "customers" ? "Get to know the people behind every order." : "Your store at a glance."}</p></div>{isAdmin && <div className="heading-actions"><button className="outline-button"><ArrowDown size={15} /> Export</button>{page !== "orders" && page !== "customers" && <button className="button button-dark" onClick={onNewProduct}><Plus size={16} /> Add product</button>}</div>}</div>
      {isAdmin ? <>
        {page === "dashboard" && <Dashboard products={products} orders={orders} customers={customers} paymentOverview={paymentOverview} productSearchAnalytics={productSearchAnalytics} searchAnalyticsLoading={searchAnalyticsLoading} onRefreshSearchAnalytics={onRefreshSearchAnalytics} revenue={revenue} onNavigate={onNavigate} onUpdateOrder={onUpdateOrder} onShiprocket={onShiprocket} shippingPendingId={shippingPendingId} onNewProduct={onNewProduct} onEditProduct={onEditProduct} onDeleteProduct={onDeleteProduct} />}
        {page === "products" && <ProductManager products={products} onNew={onNewProduct} onEdit={onEditProduct} onDelete={onDeleteProduct} />}
        {page === "orders" && <OrderList orders={orders} onUpdate={onUpdateOrder} onShiprocket={onShiprocket} shippingPendingId={shippingPendingId} />}
        {page === "customers" && <CustomerList customers={customers} orders={orders} />}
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
  return <section className="admin-card table-card"><div className="table-toolbar"><div className="admin-search"><Search size={15} /><input aria-label="Search products" placeholder="Search products..." value={searchTerm} onChange={(event) => setSearchTerm(event.target.value)} /></div><button className="outline-button"><Filter size={14} /> Filter</button><span className="table-count">{visibleProducts.length} products</span></div><div className="table-scroll"><table><thead><tr><th>PRODUCT</th><th>STATUS</th><th>INVENTORY</th><th>PRICE (250G / 500G)</th><th>CATEGORY</th><th></th></tr></thead><tbody>{visibleProducts.map((product) => <tr key={product.id}><td><div className="table-product"><img src={product.image} alt="" /><span><strong>{product.name}</strong><small>{product.id}</small></span></div></td><td><span className="status-pill status-active"><i /> Active</span></td><td><span className={product.stock < 10 ? "stock-low" : ""}>{product.stock} in stock</span></td><td><strong>{money(product.price)} / {money(product.price500)}</strong>{product.compareAt && <del className="table-compare">{money(product.compareAt)}</del>}</td><td>{product.category}</td><td><div className="row-actions"><button onClick={() => onEdit(product)} aria-label={`Edit ${product.name}`}><Pencil size={15} /></button><button onClick={() => onDelete(product)} aria-label={`Remove ${product.name}`}><X size={16} /></button></div></td></tr>)}</tbody></table></div>{!visibleProducts.length && <div className="quiet-empty">{normalizedSearch ? "No products match your search." : "No products in your catalog yet."}</div>}<div className="table-footer"><span>Showing {visibleProducts.length} of {products.length} products</span><button onClick={onNew}>Add another product <Plus size={14} /></button></div></section>;
}

function OrderList({ orders, onUpdate, onShiprocket, shippingPendingId, onRefreshTracking, trackingPendingId, compact = false }: { orders: Order[]; onUpdate?: (order: Order, status: string) => void; onShiprocket?: (order: Order) => void; shippingPendingId?: string | null; onRefreshTracking?: (order: Order) => void; trackingPendingId?: string | null; compact?: boolean }) {
  const [searchTerm, setSearchTerm] = useState("");
  if (compact) return <div className="tracking-results">{orders.map((order) => {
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
      {order.awbCode && <div className="tracking-shipment-details">Tracking ID <strong>{order.awbCode}</strong>{order.courierName && <span> · {order.courierName}</span>}</div>}
      {order.trackingHistory?.length ? <ol className="tracking-history">{[...order.trackingHistory].reverse().map((event, index) => <li key={event.eventId || `${event.status}-${event.occurredAt}-${index}`}><strong>{event.status}</strong><time>{new Date(event.occurredAt).toLocaleString()}</time>{event.location && <span>{event.location}</span>}{event.description && event.description !== event.status && <small>{event.description}</small>}</li>)}</ol> : null}
      <div className="tracking-order-actions">
        {order.trackingUrl && <a className="shipment-tracking-link" href={order.trackingUrl} target="_blank" rel="noreferrer">Track shipment <ArrowUpRight size={13} /></a>}
        {order.awbCode && onRefreshTracking && <button className="outline-button tracking-refresh" type="button" disabled={trackingPendingId === order.id} onClick={() => onRefreshTracking(order)}>{trackingPendingId === order.id ? "Refreshing…" : "Refresh tracking"}</button>}
        {!order.awbCode && <span className="tracking-pending">Carrier tracking starts after an AWB is assigned.</span>}
        {PUBLIC_WHATSAPP_NUMBER && <a className="whatsapp-order-link" href={whatsAppLink(PUBLIC_WHATSAPP_NUMBER, orderMessage)} target="_blank" rel="noreferrer"><MessageCircle size={13} /> Message us on WhatsApp</a>}
      </div>
      <div className="tracking-total">Order total <strong>{money(order.total)}</strong></div>
    </div>;
  })}</div>;
  const normalizedSearch = searchTerm.trim().toLowerCase();
  const visibleOrders = orders.filter((order) =>
    [order.id, order.customer, order.email, order.status, order.awbCode, order.shiprocketOrderId]
      .filter(Boolean)
      .some((value) => String(value).toLowerCase().includes(normalizedSearch)),
  );
  return <section className="admin-card table-card order-table-card"><div className="table-toolbar"><div className="admin-search"><Search size={15} /><input aria-label="Search orders" placeholder="Search by order, customer, email, or tracking ID..." value={searchTerm} onChange={(event) => setSearchTerm(event.target.value)} /></div><button className="outline-button"><Filter size={14} /> Filter</button><span className="table-count">{visibleOrders.length} orders</span></div><div className="table-scroll"><table><thead><tr><th>ORDER</th><th>DATE</th><th>CUSTOMER</th><th>ITEMS</th><th>STATUS</th><th>TOTAL</th><th>SHIPPING</th></tr></thead><tbody>{visibleOrders.map((order) => {
    const customerMessage = [
      `Hello ${order.customer},`,
      `Shipping update for order ${order.id}: ${order.status}.`,
      ...(order.awbCode ? [`Tracking ID: ${order.awbCode}`] : []),
      ...(order.courierName ? [`Courier: ${order.courierName}`] : []),
      ...(order.trackingUrl ? [`Track here: ${order.trackingUrl}`] : []),
    ].join("\n");
    return <tr key={order.id}><td><strong className="order-id">{order.id}</strong></td><td>{new Date(order.createdAt).toLocaleDateString(undefined, { month: "short", day: "numeric", year: "numeric" })}</td><td><div className="customer-cell"><strong>{order.customer}</strong><small>{order.email}</small></div></td><td>{order.items.reduce((sum, item) => sum + item.quantity, 0)} items</td><td><select className={`status-select ${order.status.toLowerCase()}`} aria-label={`Update status for ${order.id}`} value={order.status} onChange={(event) => onUpdate?.(order, event.target.value)}><option>Processing</option><option>Packed</option><option>Shipped</option><option>Delivered</option><option>Cancelled</option></select></td><td><strong>{money(order.total)}</strong></td><td><div className="order-shipping-actions">{order.trackingUrl && <a className="shipment-tracking-link" href={order.trackingUrl} target="_blank" rel="noreferrer">Track <ArrowUpRight size={12} /></a>}{(!order.pickupRequested || !order.awbCode) && <button className="outline-button shipment-button" disabled={!order.shipping || !onShiprocket || order.pickupRequested === true || order.status === "Cancelled" || shippingPendingId === order.id} onClick={() => onShiprocket?.(order)}>{shippingPendingId === order.id ? "Creating…" : order.shiprocketOrderId ? "Retry pickup" : "Create shipment"}</button>}{order.shipping?.phone && <a className="whatsapp-order-link" href={whatsAppLink(order.shipping.phone, customerMessage)} target="_blank" rel="noreferrer"><MessageCircle size={12} /> Message customer</a>}</div></td></tr>;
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
  return <section className="admin-card table-card"><div className="table-toolbar"><div className="admin-search"><Search size={15} /><input aria-label="Search customers" placeholder="Search by customer name, email, or phone..." value={searchTerm} onChange={(event) => setSearchTerm(event.target.value)} /></div><button className="outline-button"><Filter size={14} /> Filter</button><span className="table-count">{visibleCustomers.length} customers</span></div><div className="table-scroll"><table><thead><tr><th>CUSTOMER</th><th>ORDERS</th><th>SPENT</th><th>PHONE</th><th>JOINED</th></tr></thead><tbody>{visibleCustomers.map((customer) => { const customerOrders = orders.filter((order) => order.email === customer.email); return <tr key={customer.id}><td><div className="customer-profile"><span>{customer.name.slice(0, 1).toUpperCase()}</span><div><strong>{customer.name}</strong><small>{customer.email}</small></div></div></td><td>{customerOrders.length}</td><td><strong>{money(customerOrders.reduce((sum, order) => sum + order.total, 0))}</strong></td><td>{customer.phone || "—"}</td><td>{customer.createdAt ? new Date(customer.createdAt).toLocaleDateString(undefined, { month: "short", year: "numeric" }) : "—"}</td></tr>; })}</tbody></table></div>{!visibleCustomers.length && <div className="quiet-empty"><Users size={20} />{normalizedSearch ? "No customers match your search." : "Customer accounts will appear here when they sign up."}</div>}<div className="table-footer"><span>Showing {visibleCustomers.length} of {customers.length} customer accounts</span><span>Updated just now <Check size={13} /></span></div></section>;
}

function ProductOptions({ product, size, quantity, available, onSizeChange, onQuantityChange, onAdd }: { product: Product; size: PackSize; quantity: number; available: number; onSizeChange: (size: PackSize) => void; onQuantityChange: (quantity: number) => void; onAdd: () => void }) {
  return <div className="product-options"><p>Choose your pack size and how many you’d like.</p><div className="pack-choice-grid">{(["250g", "500g"] as const).map((pack) => <button key={pack} className={`pack-choice ${size === pack ? "selected" : ""}`} aria-pressed={size === pack} onClick={() => onSizeChange(pack)}><span>{pack}</span><strong>{money(packPrice(product, pack))}</strong><small>{pack === "250g" ? "A little to try" : "A bigger share"}</small></button>)}</div><div className="pack-quantity-row"><span><strong>Quantity</strong><small>{available} pack{available === 1 ? "" : "s"} available</small></span><div className="quantity-control"><button disabled={quantity <= 1} onClick={() => onQuantityChange(Math.max(1, quantity - 1))} aria-label="Decrease quantity"><Minus size={12} /></button><input aria-label="Quantity" type="number" min={1} max={Math.max(1, available)} value={quantity} onChange={(event) => onQuantityChange(Math.min(Math.max(1, Number(event.target.value) || 1), Math.max(1, available)))} /><button disabled={quantity >= available} onClick={() => onQuantityChange(Math.min(available, quantity + 1))} aria-label="Increase quantity"><Plus size={12} /></button></div></div><button className="button button-dark full-button" disabled={!available} onClick={onAdd}>{available ? `Add ${quantity} to bag · ${money(packPrice(product, size) * quantity)}` : "Out of stock"} <ShoppingBag size={15} /></button></div>;
}

function CartDrawer({ cart, subtotal, onClose, onQuantity, onCheckout }: { cart: CartLine[]; subtotal: number; onClose: () => void; onQuantity: (id: string, size: PackSize, delta: number) => void; onCheckout: () => void }) {
  return <div className="overlay" onMouseDown={(event) => { if (event.target === event.currentTarget) onClose(); }}>
    <aside className="cart-drawer">
      <div className="drawer-heading"><div><span className="eyebrow"><span className="eyebrow-line" /> YOUR LITTLE BAG</span><h2>The good stuff.<span className="cart-count-label">{cart.reduce((sum, line) => sum + line.quantity, 0)}</span></h2></div><button className="close-button" onClick={onClose} aria-label="Close bag"><X size={20} /></button></div>
      {cart.length ? <>
        <div className="cart-lines">{cart.map(({ product, size, quantity }) => <div className="cart-line" key={`${product.id}-${size}`}><img src={product.image} alt={product.name} /><div className="cart-line-info"><span>{product.category} · {size}</span><strong>{product.name}</strong><b>{money(packPrice(product, size))} each</b><div className="quantity-control"><button onClick={() => onQuantity(product.id, size, -1)} aria-label="Decrease quantity"><Minus size={12} /></button><span>{quantity}</span><button onClick={() => onQuantity(product.id, size, 1)} aria-label="Increase quantity"><Plus size={12} /></button></div></div><button className="remove-line" onClick={() => onQuantity(product.id, size, -quantity)} aria-label="Remove item"><X size={14} /></button></div>)}</div>
        <div className="cart-bottom">
          <div className="shipping-meter"><span>{subtotal >= FREE_SHIPPING_THRESHOLD ? "Complimentary shipping unlocked" : `You're ${money(FREE_SHIPPING_THRESHOLD - subtotal)} away from complimentary shipping`}</span><div><i style={{ width: `${Math.min(100, subtotal / FREE_SHIPPING_THRESHOLD * 100)}%` }} /></div></div>
          <div className="subtotal-row"><span>Subtotal</span><strong>{money(subtotal)}</strong></div>
          <small className="tax-note">Taxes and shipping calculated at checkout.</small>
          <button className="button button-dark checkout-button" onClick={onCheckout}>Make it yours <ArrowRight size={16} /></button>
          <div className="secure-note"><ShieldCheck size={14} /> A safe and secure checkout</div>
        </div>
      </> : <div className="cart-empty"><div className="empty-bag"><ShoppingBag size={24} /></div><h3>A little room for lovely.</h3><p>Your bag’s taking a quiet moment. Find something that feels like you.</p><button className="button button-dark" onClick={onClose}>Explore the collection <ArrowRight size={14} /></button></div>}
    </aside>
  </div>;
}

function ModalShell({ title, children, onClose, wide = false }: { title: string; children: ReactNode; onClose: () => void; wide?: boolean }) {
  return <div className="overlay modal-overlay" onMouseDown={(event) => { if (event.target === event.currentTarget) onClose(); }}><section className={`modal-card ${wide ? "wide" : ""}`}><div className="modal-top"><BrandLogo className="modal-brand-logo" /><button className="close-button" onClick={onClose} aria-label="Close dialog"><X size={19} /></button></div><h2>{title}</h2>{children}</section></div>;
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
        <form className="support-chat-input" onSubmit={sendQuestion}><input aria-label="Ask customer support" placeholder="Type your question…" value={question} onChange={(event) => setQuestion(event.target.value)} maxLength={1000} /><button aria-label="Send question" disabled={pending || !question.trim()}><Send size={16} /></button></form>
      </>}
    </section> : <button className="support-chat-toggle" onClick={() => setOpen(true)}><MessageCircle size={17} /> Chat with us</button>}
  </div>;
}

function AccountForm({ user, onSubmit, onLogout, onGoogleSignIn, notify, defaultMode, crmMode }: { user: User | null; onSubmit: (event: FormEvent<HTMLFormElement>) => void; onLogout: () => void; onGoogleSignIn: () => Promise<void>; notify: (message: string) => void; defaultMode: "login" | "signup"; crmMode: boolean }) {
  const [mode, setMode] = useState<"login" | "signup">(defaultMode);
  if (user) return <div className="account-signed-in"><span className="account-avatar">{user.name.slice(0, 1)}</span><strong>{user.name}</strong><span>{user.email}</span><button className="outline-button signout-button" onClick={onLogout}><LogOut size={15} /> Sign out</button></div>;
  return <>
    <p className="modal-intro">{crmMode ? "Sign in to manage your products, orders, and customers." : "A more personal kind of good thing. Keep track of your orders and little finds."}</p>
    {!crmMode && <>
      <button className="google-button" onClick={() => onGoogleSignIn().catch((error: Error) => notify(error.message))}><GoogleMark /> Continue with Google</button>
      <div className="form-separator"><span /> or with your email <span /></div>
    </>}
    <form className="stack-form" onSubmit={onSubmit}>
      <input type="hidden" name="mode" value={mode} />
      {crmMode ? <label>Admin email<input name="email" type="email" required autoComplete="username" placeholder="owner@example.com" /></label> : mode === "signup" && <div className="two-fields account-name-fields"><label>First name<input name="firstName" required autoComplete="given-name" /></label><label>Last name<input name="lastName" required autoComplete="family-name" /></label></div>}
      {!crmMode && <label>Email address<input name="email" type="email" required placeholder="you@example.com" autoComplete="email" /></label>}
      {!crmMode && mode === "signup" && <label>Phone number<input name="phone" type="tel" required placeholder="+1 555 123 4567" autoComplete="tel" /></label>}
      <label>Password<input name="password" type="password" required minLength={crmMode ? undefined : 8} placeholder={crmMode ? "Enter your CRM password" : "At least 8 characters"} autoComplete={mode === "signup" ? "new-password" : "current-password"} /></label>
      {!crmMode && mode === "signup" && <label>Re-enter password<input name="confirmPassword" type="password" required minLength={8} placeholder="Enter your password again" autoComplete="new-password" /></label>}
      {((crmMode && firebaseAuthConfigured) || (!crmMode && mode === "login")) && <label>{crmMode ? "First-time admin setup key" : "CRM admin setup key"} <span className="optional">(store owner only)</span><input name="adminSetupKey" type="password" autoComplete="off" placeholder="Leave blank to sign in" /></label>}
      <button className="button button-dark full-button">{crmMode ? "Sign in to CRM" : mode === "signup" ? "Sign up" : "Sign in"} <ArrowRight size={15} /></button>
    </form>
    {!crmMode && <p className="switch-mode">{mode === "signup" ? "Already found us before?" : "New around here?"} <button onClick={() => setMode(mode === "signup" ? "login" : "signup")}>{mode === "signup" ? "Sign in" : "Create an account"}</button></p>}
    {!crmMode && <p className="privacy-note"><ShieldCheck size={12} /> Your details stay yours. Always.</p>}
  </>;
}

function CheckoutForm({ user, busy, onSubmit }: { user: User | null; busy: boolean; onSubmit: (event: FormEvent<HTMLFormElement>) => void }) {
  const [firstName, ...remainingName] = (user?.name || "").split(" ");
  return <><p className="modal-intro">A few delivery details, then a secure payment. Your payment is processed by Razorpay.</p><div className="checkout-assurance"><ShieldCheck size={16} /> Secure Razorpay checkout <span>·</span> Complimentary shipping over {money(FREE_SHIPPING_THRESHOLD)}</div><form className="stack-form checkout-form" onSubmit={onSubmit}>
    <div className="two-fields"><label>First name<input name="firstName" required maxLength={80} defaultValue={firstName || ""} autoComplete="given-name" /></label><label>Last name<input name="lastName" required maxLength={80} defaultValue={remainingName.join(" ")} autoComplete="family-name" /></label></div>
    <div className="two-fields"><label>Email address<input name="email" type="email" required defaultValue={user?.email || ""} placeholder="you@example.com" autoComplete="email" /></label><label>Phone number<input name="phone" type="tel" required minLength={7} maxLength={24} defaultValue={user?.phone || ""} placeholder="+91 98765 43210" autoComplete="tel" /></label></div>
    <label>Address line 1<input name="address1" required maxLength={200} placeholder="House number and street" autoComplete="address-line1" /></label>
    <label>Address line 2 <span className="optional">(optional)</span><input name="address2" maxLength={200} placeholder="Apartment, suite, floor" autoComplete="address-line2" /></label>
    <label>Nearby landmark <span className="optional">(optional)</span><input name="landmark" maxLength={120} placeholder="A nearby place to help your delivery" /></label>
    <div className="two-fields"><label>City<input name="city" required maxLength={100} autoComplete="address-level2" /></label><label>State / region<input name="state" required maxLength={100} autoComplete="address-level1" /></label></div>
    <div className="two-fields"><label>Country<input name="country" required maxLength={100} defaultValue="India" autoComplete="country-name" /></label><label>PIN / postal code<input name="pincode" required minLength={3} maxLength={12} autoComplete="postal-code" /></label></div>
    <button className="button button-dark full-button" disabled={busy}>{busy ? "Preparing secure checkout…" : "Continue to payment"} {!busy && <CreditCard size={15} />}</button>
  </form><p className="privacy-note"><ShieldCheck size={12} /> Your delivery details are used only to fulfil your order.</p></>;
}

function ProductForm({ product, onSubmit, onCancel }: { product: Product | null; onSubmit: (event: FormEvent<HTMLFormElement>) => void; onCancel: () => void }) {
  const [image, setImage] = useState(product?.image || "");
  const [imageError, setImageError] = useState("");
  const fileChanged = (event: React.ChangeEvent<HTMLInputElement>) => {
    const file = event.currentTarget.files?.[0];
    if (!file) return;
    if (!["image/jpeg", "image/png", "image/webp", "image/gif"].includes(file.type)) { setImageError("Choose a JPEG, PNG, WebP, or GIF image."); return; }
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
        <small className="image-help">JPEG, PNG, WebP, or GIF · up to 5 MB</small>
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
