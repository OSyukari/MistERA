--39803 トリップアロマージ－カナンガ (Trip Aromage Cananga)
local s,id=GetID()
function s.initial_effect(c)
	--① If sent to GY (HOPT): add 1 TripAroma card from Deck to hand, then +1 player Aphrodisiac Counter on opponent
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_TOHAND+CATEGORY_SEARCH)
	e1:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e1:SetProperty(EFFECT_FLAG_DELAY)
	e1:SetCode(EVENT_TO_GRAVE)
	e1:SetCountLimit(1,id)
	e1:SetTarget(s.thtg)
	e1:SetOperation(s.thop)
	c:RegisterEffect(e1)
	--② GY Ignition (HOPT): pay 800 LP; place self face-up in opp S/T Zone if no Cananga there
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetType(EFFECT_TYPE_IGNITION)
	e2:SetRange(LOCATION_GRAVE)
	e2:SetCountLimit(1,id+100000)
	e2:SetCondition(s.plcon)
	e2:SetCost(s.plcost)
	e2:SetTarget(s.pltg)
	e2:SetOperation(s.plop)
	c:RegisterEffect(e2)
	--③ End Phase (mandatory in S/T Zone): +1 player Aphrodisiac Counter on controller, inflict 100 damage per counter to controller
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(id,2))
	e3:SetCategory(CATEGORY_DAMAGE)
	e3:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F)
	e3:SetCode(EVENT_PHASE+PHASE_END)
	e3:SetRange(LOCATION_SZONE)
	e3:SetCountLimit(1)
	e3:SetCondition(function(e) return e:GetHandler():IsFaceup() end)
	e3:SetOperation(s.epop)
	c:RegisterEffect(e3)
end

local function getPlayerAphro(p)
	return Duel.GetFlagEffect(p,COUNTER_APHRODISIAC)>0 and Duel.GetFlagEffectLabel(p,COUNTER_APHRODISIAC) or 0
end
local function addPlayerAphro(p,delta)
	local cur=getPlayerAphro(p)+(delta or 1)
	if cur<0 then cur=0 end
	if Duel.GetFlagEffect(p,COUNTER_APHRODISIAC)==0 then
		Duel.RegisterFlagEffect(p,COUNTER_APHRODISIAC,0,0,1,cur)
	else
		Duel.SetFlagEffectLabel(p,COUNTER_APHRODISIAC,cur)
	end
	return cur
end

function s.thfilter(c)
	return c:IsSetCard(SET_TRIP_AROMA) and c:IsAbleToHand()
end
function s.thtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.thfilter,tp,LOCATION_DECK,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK)
end
function s.thop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	local g=Duel.SelectMatchingCard(tp,s.thfilter,tp,LOCATION_DECK,0,1,1,nil)
	if #g>0 and Duel.SendtoHand(g,nil,REASON_EFFECT)>0 then
		Duel.ConfirmCards(1-tp,g)
		local ct=addPlayerAphro(1-tp,1)
		Era.Trigger(c,"arouse",nil,ct,c,tp)
	end
end

function s.plcon(e,tp,eg,ep,ev,re,r,rp)
	return not Duel.IsExistingMatchingCard(function(tc) return tc:IsFaceup() and tc:IsCode(id) end,tp,0,LOCATION_SZONE,1,nil)
end
function s.plcost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.CheckLPCost(tp,800) end
	Duel.PayLPCost(tp,800)
end
function s.pltg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(1-tp,LOCATION_SZONE)>0 end
end
function s.plop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if c:IsRelateToEffect(e) and Duel.GetLocationCount(1-tp,LOCATION_SZONE)>0 then
		Era.Trigger(c,"bloom",nil,1,c,tp)
		if Duel.MoveToField(c,tp,1-tp,LOCATION_SZONE,POS_FACEUP,true) then
			local e1=Effect.CreateEffect(c)
			e1:SetCode(EFFECT_CHANGE_TYPE)
			e1:SetType(EFFECT_TYPE_SINGLE)
			e1:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
			e1:SetReset(RESET_EVENT+RESETS_STANDARD-RESET_TURN_SET)
			e1:SetValue(TYPE_SPELL+TYPE_CONTINUOUS)
			c:RegisterEffect(e1)
		end
	end
end

function s.epop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or not c:IsFaceup() then return end
	local ct=addPlayerAphro(tp,1)
	Era.Trigger(c,"endPhase",nil,ct,c,tp)
	Duel.Damage(tp,ct*100,REASON_EFFECT)
end
