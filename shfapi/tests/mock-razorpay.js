const originalFetch = globalThis.fetch;

globalThis.fetch = async (input, options) => {
  const url = typeof input === "string" ? input : input instanceof URL ? input.href : input.url;
  if (url.startsWith("https://api.razorpay.com/v1/payments/") && !options?.method) {
    const paymentId = url.slice("https://api.razorpay.com/v1/payments/".length);
    const failed = paymentId === "pay_test_failed_mock";
    return new Response(JSON.stringify({
      id: paymentId,
      order_id: "order_test_mock",
      amount: 10_000,
      currency: "INR",
      status: failed ? "failed" : "captured",
      ...(failed ? { error_description: "Test payment attempt failed." } : {}),
    }), {
      status: 200,
      headers: { "Content-Type": "application/json" },
    });
  }
  if (url === "https://api.razorpay.com/v1/orders" && options?.method === "POST") {
    const request = JSON.parse(options.body);
    return new Response(JSON.stringify({
      id: "order_test_mock",
      amount: request.amount,
      currency: request.currency,
    }), {
      status: 200,
      headers: { "Content-Type": "application/json" },
    });
  }
  if (url === "https://apiv2.shiprocket.in/v1/external/auth/login" && options?.method === "POST") {
    return new Response(JSON.stringify({ token: "shiprocket-test-token" }), {
      status: 200,
      headers: { "Content-Type": "application/json" },
    });
  }
  if (url === "https://apiv2.shiprocket.in/v1/external/orders/create/adhoc" && options?.method === "POST") {
    return new Response(JSON.stringify({
      order_id: 501,
      shipment_id: 602,
      awb_code: null,
      courier_name: null,
    }), {
      status: 200,
      headers: { "Content-Type": "application/json" },
    });
  }
  if (url === "https://apiv2.shiprocket.in/v1/external/courier/assign/awb" && options?.method === "POST") {
    return new Response(JSON.stringify({
      awb_assign_status: 1,
      response: { data: { awb_code: "AWB-TEST-1", courier_name: "Test Courier" } },
    }), {
      status: 200,
      headers: { "Content-Type": "application/json" },
    });
  }
  if (url === "https://apiv2.shiprocket.in/v1/external/courier/generate/pickup" && options?.method === "POST") {
    return new Response(JSON.stringify({ pickup_status: 1, response: "Pickup scheduled" }), {
      status: 200,
      headers: { "Content-Type": "application/json" },
    });
  }
  if (url === "https://apiv2.shiprocket.in/v1/external/courier/track/awb/AWB-TEST-1" && !options?.method) {
    return new Response(JSON.stringify({
      tracking_data: {
        track_status: 1,
        shipment_track: [{
          awb_code: "AWB-TEST-1",
          courier_name: "Test Courier",
          current_status: "IN TRANSIT",
          current_location: "Pune Hub",
          updated_at: "2027-01-02 10:00:00",
        }],
        shipment_track_activities: [{
          date: "2027-01-02 10:00:00",
          status: "X-ILL2F",
          activity: "In Transit - Shipment received at facility",
          location: "Pune Hub",
          "sr-status-label": "IN TRANSIT",
        }],
        track_url: "https://shiprocket.co/tracking/AWB-TEST-1",
      },
    }), {
      status: 200,
      headers: { "Content-Type": "application/json" },
    });
  }
  if (url.startsWith("https://graph.facebook.com/") && options?.method === "POST") {
    return new Response(JSON.stringify({ messages: [{ id: "wamid_test_mock" }] }), {
      status: 200,
      headers: { "Content-Type": "application/json" },
    });
  }
  if (url === "https://api.resend.com/emails" && options?.method === "POST") {
    return new Response(JSON.stringify({ id: "email_test_mock" }), {
      status: 200,
      headers: { "Content-Type": "application/json" },
    });
  }
  if (url === "https://api.openai.com/v1/chat/completions" && options?.method === "POST") {
    return new Response(JSON.stringify({ choices: [{ message: { content: "Our catalog includes traditional sweets and pickles." } }] }), {
      status: 200,
      headers: { "Content-Type": "application/json" },
    });
  }
  return originalFetch(input, options);
};
