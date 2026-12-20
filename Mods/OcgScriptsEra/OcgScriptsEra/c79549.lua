--79549 尻穴の指名者 (Called by the Anus)
local s,id=GetID()
function s.initial_effect(c)
	--①a Quick-Play: Target 1 gendered card in opponent's GY -> banish it & negate effects of cards with that name until end of next turn
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_REMOVE)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetTarget(s.target1)
	e1:SetOperation(s.activate1)
	c:RegisterEffect(e1)
	--①b Quick-Play (Chain): When opponent chains a gendered card's effect from hand to your card/effect -> negate its effect & banish it from hand & negate same name until end of next turn
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetCategory(CATEGORY_DISABLE+CATEGORY_REMOVE)
	e2:SetType(EFFECT_TYPE_ACTIVATE)
	e2:SetCode(EVENT_CHAINING)
	e2:SetCondition(s.con2)
	e2:SetTarget(s.tg2)
	e2:SetOperation(s.op2)
	c:RegisterEffect(e2)
	--② GY Ignition (up to 3/turn): return the banished card to opponent's GY & return this card to hand; rest of duel 79549 can only target that card's code
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(id,2))
	e3:SetCategory(CATEGORY_TOGRAVE+CATEGORY_TOHAND)
	e3:SetType(EFFECT_TYPE_IGNITION)
	e3:SetRange(LOCATION_GRAVE)
	e3:SetCountLimit(3,id)
	e3:SetCondition(s.gycon)
	e3:SetTarget(s.gytg)
	e3:SetOperation(s.gyop)
	c:RegisterEffect(e3)
end

--Per-duel state stored via player flags:
--flag id: last banished code (label)
--flag id+1: locked code once ② has been used (label)
function s.locked_code(tp)
	if Duel.GetFlagEffect(tp,id+1)>0 then
		return Duel.GetFlagEffectLabel(tp,id+1)
	end
	return 0
end
function s.last_code(tp)
	if Duel.GetFlagEffect(tp,id)>0 then
		return Duel.GetFlagEffectLabel(tp,id)
	end
	return 0
end
function s.record_banish(tp,code)
	if Duel.GetFlagEffect(tp,id)==0 then
		Duel.RegisterFlagEffect(tp,id,0,0,1,code)
	else
		Duel.SetFlagEffectLabel(tp,id,code)
	end
end
function s.apply_negate_code(c,tp,code)
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_FIELD)
	e1:SetCode(EFFECT_DISABLE)
	e1:SetTargetRange(LOCATION_MZONE,LOCATION_MZONE)
	e1:SetTarget(function(eff,tc) return tc:IsOriginalCodeRule(code) end)
	e1:SetReset(RESET_PHASE+PHASE_END,2)
	Duel.RegisterEffect(e1,tp)
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e2:SetCode(EVENT_CHAIN_SOLVING)
	e2:SetCondition(function(eff,p,eg,ep,ev,re,r,rp) return re:GetHandler():IsOriginalCodeRule(code) end)
	e2:SetOperation(function(eff,p,eg,ep,ev,re,r,rp) Duel.NegateEffect(ev) end)
	e2:SetReset(RESET_PHASE+PHASE_END,2)
	Duel.RegisterEffect(e2,tp)
end

function s.rmfilter(c,tp)
	if not (Era.IsGendered(c) and c:IsAbleToRemove()) then return false end
	local lock=s.locked_code(tp)
	return lock==0 or c:IsCode(lock)
end
function s.target1(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsControler(1-tp) and chkc:IsLocation(LOCATION_GRAVE) and s.rmfilter(chkc,tp) end
	if chk==0 then return Duel.IsExistingTarget(s.rmfilter,tp,0,LOCATION_GRAVE,1,nil,tp) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
	local g=Duel.SelectTarget(tp,s.rmfilter,tp,0,LOCATION_GRAVE,1,1,nil,tp)
	Duel.SetOperationInfo(0,CATEGORY_REMOVE,g,1,0,0)
end
function s.activate1(e,tp,eg,ep,ev,re,r,rp)
	local tc=Duel.GetFirstTarget()
	if tc and tc:IsRelateToEffect(e) and Duel.Remove(tc,POS_FACEUP,REASON_EFFECT)>0 then
		local code=tc:GetOriginalCodeRule()
		s.record_banish(tp,code)
		s.apply_negate_code(e:GetHandler(),tp,code)
		Era.Trigger(e:GetHandler(),"called",tc,0,e:GetHandler())
	end
end

function s.con2(e,tp,eg,ep,ev,re,r,rp)
	if rp==tp or ev<2 then return false end
	local prev_p=Duel.GetChainInfo(ev-1,CHAININFO_TRIGGERING_PLAYER)
	if prev_p~=tp then return false end
	local rc=re:GetHandler()
	if not (rc and re:GetActivateLocation()==LOCATION_HAND and Era.IsGendered(rc)) then return false end
	local lock=s.locked_code(tp)
	return (lock==0 or rc:IsCode(lock)) and Duel.IsChainDisablable(ev)
end
function s.tg2(e,tp,eg,ep,ev,re,r,rp,chk)
	local rc=re:GetHandler()
	if chk==0 then return rc and rc:IsAbleToRemove() end
	Duel.SetOperationInfo(0,CATEGORY_DISABLE,eg,1,0,0)
	Duel.SetOperationInfo(0,CATEGORY_REMOVE,rc,1,0,0)
end
function s.op2(e,tp,eg,ep,ev,re,r,rp)
	local rc=re:GetHandler()
	if Duel.NegateEffect(ev) and rc and rc:IsRelateToEffect(re) and Duel.Remove(rc,POS_FACEUP,REASON_EFFECT)>0 then
		local code=rc:GetOriginalCodeRule()
		s.record_banish(tp,code)
		s.apply_negate_code(e:GetHandler(),tp,code)
		Era.Trigger(e:GetHandler(),"called",rc,0,e:GetHandler())
	end
end

function s.gyfilter(c,code)
	return c:IsFaceup() and c:IsOriginalCodeRule(code)
end
function s.gycon(e,tp,eg,ep,ev,re,r,rp)
	local code=s.last_code(tp)
	return code~=0 and Duel.IsExistingMatchingCard(s.gyfilter,tp,0,LOCATION_REMOVED,1,nil,code)
end
function s.gytg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsAbleToHand() end
	Duel.SetOperationInfo(0,CATEGORY_TOGRAVE,nil,1,1-tp,LOCATION_REMOVED)
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,c,1,0,0)
end
function s.gyop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local code=s.last_code(tp)
	if code==0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local g=Duel.SelectMatchingCard(tp,s.gyfilter,tp,0,LOCATION_REMOVED,1,1,nil,code)
	if #g>0 and Duel.SendtoGrave(g,REASON_EFFECT+REASON_RETURN)>0 and c:IsRelateToEffect(e) then
		Duel.SendtoHand(c,nil,REASON_EFFECT)
		Duel.ConfirmCards(1-tp,c)
		if Duel.GetFlagEffect(tp,id+1)==0 then
			Duel.RegisterFlagEffect(tp,id+1,0,0,1,code)
		end
	end
end
