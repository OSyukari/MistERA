--39610 幻惑の振り子 (Hypnotic Pendulum)
local s,id=GetID()
function s.initial_effect(c)
	--① Quick Effect from hand: when opponent's face-up female monster activates an effect -> send self to GY, negate that effect, take control of it until the end of your next turn
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_DISABLE+CATEGORY_CONTROL)
	e1:SetType(EFFECT_TYPE_QUICK_O)
	e1:SetCode(EVENT_CHAINING)
	e1:SetRange(LOCATION_HAND)
	e1:SetCountLimit(1,id)
	e1:SetCondition(s.negcon)
	e1:SetCost(s.negcost)
	e1:SetTarget(s.negtg)
	e1:SetOperation(s.negop)
	c:RegisterEffect(e1)
	--② GY Trigger: when a Level 1 LIGHT monster is sent to GY -> add self to hand
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetCategory(CATEGORY_TOHAND)
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e2:SetProperty(EFFECT_FLAG_DELAY)
	e2:SetCode(EVENT_TO_GRAVE)
	e2:SetRange(LOCATION_GRAVE)
	e2:SetCountLimit(1,id+100000)
	e2:SetCondition(s.thcon)
	e2:SetTarget(s.thtg)
	e2:SetOperation(s.thop)
	c:RegisterEffect(e2)
end

function s.negcon(e,tp,eg,ep,ev,re,r,rp)
	if rp==tp or not re:IsActiveType(TYPE_MONSTER) then return false end
	local rc=re:GetHandler()
	return rc and rc:IsLocation(LOCATION_MZONE) and rc:IsControler(1-tp)
		and rc:IsFaceup() and Era.IsFemale(rc) and Duel.IsChainDisablable(ev)
end
function s.negcost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return e:GetHandler():IsAbleToGraveAsCost() end
	Duel.SendtoGrave(e:GetHandler(),REASON_COST)
end
function s.negtg(e,tp,eg,ep,ev,re,r,rp,chk)
	local rc=re:GetHandler()
	if chk==0 then return rc and rc:IsControlerCanBeChanged() end
	Duel.SetOperationInfo(0,CATEGORY_DISABLE,eg,1,0,0)
	Duel.SetOperationInfo(0,CATEGORY_CONTROL,rc,1,0,0)
end
function s.negop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local rc=re:GetHandler()
	if rc then
		local code=rc:GetOriginalCodeRule()
		--Block opponent from resolving any effects of that card name for the rest of this chain
		local ep1=Effect.CreateEffect(c)
		ep1:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
		ep1:SetCode(EVENT_CHAIN_SOLVING)
		ep1:SetLabel(code)
		ep1:SetCondition(function(eff,p,eg2,ep2,ev2,re2,r2,rp2)
			return rp2==1-p and re2:GetHandler():IsOriginalCodeRule(eff:GetLabel())
		end)
		ep1:SetOperation(function(eff,p,eg2,ep2,ev2,re2,r2,rp2) Duel.NegateEffect(ev2) end)
		ep1:SetReset(RESET_CHAIN)
		Duel.RegisterEffect(ep1,tp)
	end
	if Duel.NegateEffect(ev) and rc and rc:IsRelateToEffect(re) and rc:IsControler(1-tp) then
		local tct=(Duel.GetTurnPlayer()==tp) and 2 or 1
		if Duel.GetControl(rc,tp,PHASE_END+RESET_SELF_TURN,tct) then
			if rc:IsControler(tp) then Era.GrantTouch(rc) end
			Era.Trigger(c,"hypnotize",rc,0,c)
		end
	end
end

function s.thfilter(c)
	return c:IsType(TYPE_MONSTER) and c:IsAttribute(ATTRIBUTE_LIGHT) and c:IsLevel(1)
end
function s.thcon(e,tp,eg,ep,ev,re,r,rp)
	return eg:IsExists(s.thfilter,1,e:GetHandler())
end
function s.thtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return e:GetHandler():IsAbleToHand() end
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,e:GetHandler(),1,0,0)
end
function s.thop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if c:IsRelateToEffect(e) then
		Duel.SendtoHand(c,nil,REASON_EFFECT)
		Duel.ConfirmCards(1-tp,c)
	end
end
