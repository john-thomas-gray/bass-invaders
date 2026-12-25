Q1;
A.Q2; //[1,2,3] acd = [1,2,4,5,6] b =  [1,2,4, 5] B. the three arrays in the previous answer C. false, true, true, false, false, true
const original = {
  name: "John",
  settings: {
    theme: "dark",
    notifications: true,
  },
  scores: [10, 20],
};

const a = original;
const b = { ...original };
const c = structuredClone(original);

a.name = "David";
b.settings.theme = "light";
c.scores.push(30);
b.scores.push(40);

b.settings = {
  theme: "blue",
  notifications: false,
};

original.settings.notifications = false;

A. original and a = {
  name: "David",
  settings: {
    theme: "light",
    notifications: true,
  },
  scores: [10, 20, 40],
};
b = {
  name: "John",
  settings: {
    theme: "blue",
    notifications: false,
  },
  scores: [10, 20, 40],
};
c = {
  name: "John",
  settings: {
    theme: "dark",
    notifications: true,
  },
  scores: [10, 20, 30],
};
B. true, false, false, true, false, false
C. b's settings holds a reference to a distinct object after reassignment, so changes to original.settings and other objects that share the original obj don't affect b's settings obj

Q3.
function process(
  count: number, // 5
  user: { score: number }, //{ score: 20 }
  items: number[] // [1, 2]
) {
  const backup = items; // [1, 2]

  count += 10; // count = 15
  user.score += 10; // user.score = 30
  items.push(3); // items = [1, 2, 3]

  user = { score: 100 }; // user = { score: 100 }
  items = [...items, 4]; // items = [1, 2, 3, 4]

  backup.push(5); // backup = [1,2,3,5]

  return { count, user, items }; // {15, { score: 100 }, [1,2,3,4]}
}

let x = 5;
const y = { score: 20 };
const z = [1, 2];

const result = process(x, y, z);

A. x = 5, y = { score: 30 }, z = [1,2 3]
B. {15, { score: 100 }, [1,2,3,4]}
C. false, false, false
D. Objects passed as arguments in a function pass references to the original objects
therefore, changes to those objects mutate them. However, after reassignment happens
user and items reference new objects. count variable holds a basic data type so its value
is passed in, rather than a reference to its original variable.

Q4.
A.
const data = Object.freeze({
  count: 5,
  nested: { count: 10 },
  numbers: [1, 2]
});

data.nested.count++; // count = 11
data.numbers.push(3); // numbers = [1, 2]

console.log(data.nested.count); "11"
console.log(data.numbers); "[1,2,3]"

data.count++; // TypeError execution stops. freeze prevents shallow mutations

console.log(data.count);

B.
let a = { value: 10 };
const b = Object.freeze(a);

console.log(a === b); // false

a = { value: 20 };

console.log(a.value); // 20
console.log(b.value); // 10

C.
const original = {
  created: new Date("2025-01-01"),
  tags: new Set(["a", "b"]),
  value: undefined,
  settings: { enabled: true }
};

const a = JSON.parse(JSON.stringify(original));
const b = structuredClone(original);
a = {
  created: string,
  tags: null,
  settings: null
};
b = {
  created: new Date("2025-01-01"),
  tags: new Set(["a", "b"]),
  value: undefined,
  settings: { enabled: true }
};
D.
const allows reassignment but not mutation
Object.freeze() prevents mutations to shallow properties
structuredClone creates a deep copy that you can change however

Q5.
const state = {
  currentUser: "John",
  projects: [
    {
      id: 1,
      name: "Website",
      settings: {
        public: false,
        notifications: true
      }
    },
    {
      id: 2,
      name: "Mobile App",
      settings: {
        public: true,
        notifications: false
      }
    },
    {
      id: 3,
      name: "Dashboard",
      settings: {
        public: false,
        notifications: true
      }
    }
  ]
};
A.
function toggleNotifications(state, projectId){
  if(!state.projects) return state;

  return {
    ...state,
    projects: state.projects.map(p => p.id === projectId
      ? {...p, settings:
          {...p.settings,
            notifications: !p.settings.notifications

          }
        }
      : p
    )}
}
B. state, projects array p, settings <- 4
C. false, false, true, false, true, false

D. Deepcloning the entire state woudl causing every nested property to be duplicated, leading to a bunch of wasted memory. In react, state values related to these properties would fire every time any update was made to any prop, causing rerenders
