--A閃刀術式－エクスタシーブラスト / A-Sky Striker Maneuver - Hallucinogenic Blast
local s,id=GetID()
function s.initial_effect(c)
	--Activate (Continuous Trap; only while you control an "Azalea" monster)
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_ACTIVATE)
	e0:SetCode(EVENT_FREE_CHAIN)
	e0:SetCondition(s.azacon)
	c:RegisterEffect(e0)
	--① While face-up and you control an "Azalea" monster (no OPT, faithful to ERB):
	--   Target 1 face-up opp Female monster; destroy it, and send 1 "A-Sky Striker" card from Deck to GY
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_DESTROY+CATEGORY_TOGRAVE)
	e1:SetType(EFFECT_TYPE_QUICK_O)
	e1:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetRange(LOCATION_SZONE)
	e1:SetCondition(s.azacon)
	e1:SetTarget(s.destg)
	e1:SetOperation(s.desop)
	c:RegisterEffect(e1)
end

function s.azafilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_AZALEA)
end
function s.azacon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.IsExistingMatchingCard(s.azafilter,tp,LOCATION_MZONE,0,1,nil)
end
function s.femfilter(c)
	return c:IsFaceup() and Era.IsFemale(c)
end
function s.tgfilter(c)
	return c:IsSetCard(SET_A_SKY_STRIKER) and c:IsAbleToGrave()
end
function s.destg(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsLocation(LOCATION_MZONE) and chkc:IsControler(1-tp) and s.femfilter(chkc) end
	if chk==0 then
		return Duel.IsExistingTarget(s.femfilter,tp,0,LOCATION_MZONE,1,nil)
			and Duel.IsExistingMatchingCard(s.tgfilter,tp,LOCATION_DECK,0,1,nil)
	end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DESTROY)
	local g=Duel.SelectTarget(tp,s.femfilter,tp,0,LOCATION_MZONE,1,1,nil)
	Duel.SetOperationInfo(0,CATEGORY_DESTROY,g,1,0,0)
	Duel.SetOperationInfo(0,CATEGORY_TOGRAVE,nil,1,tp,LOCATION_DECK)
end
function s.desop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) then return end
	local tc=Duel.GetFirstTarget()
	if tc and tc:IsRelateToEffect(e) and Duel.Destroy(tc,REASON_EFFECT)>0 then
		-- JP 99811 L117-120: solo EROTIC_MOVE("絶頂光線", target, -1, 300).
		Era.Trigger(c,"orgasm_laser",tc,0,c)
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
		local g=Duel.SelectMatchingCard(tp,s.tgfilter,tp,LOCATION_DECK,0,1,1,nil)
		if #g>0 then
			Duel.SendtoGrave(g,REASON_EFFECT)
		end
	end
end

