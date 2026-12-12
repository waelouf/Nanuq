# Nanuq — LinkedIn Post

Created: 2026-05-19
Platform: LinkedIn (Wael's personal profile)
Status: READY — post any weekday morning
Timing: Post Tue or Wed morning for best reach. Works as standalone post or paired with Dev.to/IH publish.

---

## Post (single LinkedIn post)

```
I built an open-source tool because I was tired of switching between 5 browser tabs.

Every time I worked with a messaging stack that had Kafka, Redis, and RabbitMQ, I'd spend the first 20 minutes of a debugging session tab-switching between Kafka UI, RedisInsight, and the RabbitMQ management console. Add AWS SQS and Azure Service Bus and it becomes 5 separate tools, 5 credential sets, 5 different UX conventions.

So I built Nanuq: a single web UI that manages all 5 from one interface. Docker Compose, one command, everything in one screen.

What it does:
→ Kafka — topic browser, consumer group offset monitoring, message publish/consume
→ Redis — all 6 data types (Strings, Hashes, Lists, Sets, Sorted Sets, Streams) with inline editing
→ RabbitMQ — exchange/queue browser, bindings, message operations
→ AWS SQS/SNS — queue and topic management, 15 regions, cross-region
→ Azure Service Bus — queues, topics, subscriptions, 30+ regions

The v2.0.1 release shipped with 478 automated tests across all 5 platforms — 155 backend (.NET 10 minimal APIs), 323 frontend (Vue.js 3). Starting from 5% coverage to 81.57% in one sprint. That sprint changed how I think about test coverage in open source.

One known limitation worth naming honestly: the credential encryption uses Windows DPAPI. On Linux/macOS Docker hosts it silently fails — credentials aren't protected. v2.1 fixes this with a proper cross-platform abstraction. If you run Docker on Linux, keep that in mind.

GitHub: github.com/waelouf/Nanuq
```

---

## Notes

- This is a persona-driven builder post. Personal, honest about the limitation.
- The "5 tabs" hook is immediately relatable for anyone who has worked with distributed systems.
- The test coverage sprint angle ("5% to 81.57% in one sprint") is the interesting engineering story.
- Don't post LinkedIn and Dev.to on the same day — stagger by 1-2 days.
- Comment with the GitHub URL (LinkedIn algorithm penalizes external links in post body — but the post above already has it embedded, which is fine for low reach; consider moving to comment if engagement is the priority).
