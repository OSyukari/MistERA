-- 婿霊獣の奉納祭 / Offering Festival of the Groom Ritual Beasts (79736)
local s,id=GetID()
local SET_GROOM_RITUAL_BEAST=SET_GROOM_RITUAL_BEAST or 0xe81
local SET_RITUAL_BEAST=SET_RITUAL_BEAST or 0xb5

function s.initial_effect(c)
	-- Activate
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_ACTIVATE)
	e0:SetCode(EVENT_FREE_CHAIN)
	e0:SetHintTiming(0,TIMINGS_CHECK_MONSTER+TIMING_END_PHASE)
	c:RegisterEffect(e0)
	-- ① Groom Ritual Beast monsters you control gain 300 ATK per your face-down monsters + your Xyz materials
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_FIELD)
	e1:SetCode(EFFECT_UPDATE_ATTACK)
	e1:SetRange(LOCATION_SZONE)
	e1:SetTargetRange(LOCATION_MZONE,0)
	e1:SetTarget(aux.TargetBoolFunction(Card.IsSetCard,SET_GROOM_RITUAL_BEAST))
	e1:SetValue(s.atkval)
	c:RegisterEffect(e1)
	-- ② Quick Effect: Target 1 face-up card; shuffle 2 Groom Ritual Beast cards from GY/banished into Deck, destroy it (or corrupt non-Groom-Ritual-Beast Female monster)
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,0))
	e2:SetCategory(CATEGORY_TODECK+CATEGORY_DESTROY+CATEGORY_POSITION)
	e2:SetType(EFFECT_TYPE_QUICK_O)
	e2:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e2:SetCode(EVENT_FREE_CHAIN)
	e2:SetRange(LOCATION_SZONE)
	e2:SetHintTiming(0,TIMINGS_CHECK_MONSTER+TIMING_END_PHASE)
	e2:SetCountLimit(1,id+100000)
	e2:SetTarget(s.destg)
	e2:SetOperation(s.desop)
	c:RegisterEffect(e2)
end

function s.atkval(e,c)
	local tp=e:GetHandlerPlayer()
	local fd=Duel.GetMatchingGroupCount(Card.IsFacedown,tp,LOCATION_MZONE,0,nil)
	local ov=Duel.GetOverlayCount(tp,1,0)
	return (fd+ov)*300
end

function s.tdfilter(c)
	return c:IsSetCard(SET_GROOM_RITUAL_BEAST) and c:IsAbleToDeck()
		and (c:IsLocation(LOCATION_GRAVE) or c:IsFaceup())
end
function s.destg(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsOnField() and chkc:IsFaceup() end
	if chk==0 then
		return Duel.IsExistingMatchingCard(s.tdfilter,tp,LOCATION_GRAVE+LOCATION_REMOVED,0,2,nil)
			and Duel.IsExistingTarget(Card.IsFaceup,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,1,nil)
	end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEUP)
	local g=Duel.SelectTarget(tp,Card.IsFaceup,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,1,1,nil)
	Duel.SetOperationInfo(0,CATEGORY_TODECK,nil,2,tp,LOCATION_GRAVE+LOCATION_REMOVED)
	Duel.SetOperationInfo(0,CATEGORY_DESTROY,g,1,0,0)
end

function s.desop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) then return end
	local tdg=Duel.GetMatchingGroup(s.tdfilter,tp,LOCATION_GRAVE+LOCATION_REMOVED,0,nil)
	if #tdg<2 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
	local sg=tdg:Select(tp,2,2,nil)
	if Duel.SendtoDeck(sg,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)<2 then return end
	local tc=Duel.GetFirstTarget()
	if not tc or not tc:IsRelateToEffect(e) or not tc:IsFaceup() then return end
	if tc:IsLocation(LOCATION_MZONE) and Era.IsFemale(tc) and not tc:IsSetCard(SET_GROOM_RITUAL_BEAST) then
		Era.Trigger(c,"feast_female",tc,0,tc,tp)
		-- Grant Flip effect (persists while face-down via RESET_EVENT+RESETS_STANDARD-RESET_TURN_SET)
		local fe=Effect.CreateEffect(c)
		fe:SetDescription(aux.Stringid(id,1))
		fe:SetCategory(CATEGORY_CONTROL+CATEGORY_TOHAND+CATEGORY_SEARCH)
		fe:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_FLIP+EFFECT_TYPE_TRIGGER_F)
		fe:SetLabel(tp)
		fe:SetOperation(s.corruptflipop)
		fe:SetReset(RESET_EVENT+RESETS_STANDARD-RESET_TURN_SET)
		tc:RegisterEffect(fe,true)
		Duel.ChangePosition(tc,POS_FACEDOWN_DEFENSE)
	else
		Era.Trigger(c,"feast",c,0,c,tp)
		Duel.Destroy(tc,REASON_EFFECT)
	end
end

function s.erafilter(c)
	return Era.IsEraCard(c) and c:IsAbleToHand()
end
function s.corruptflipop(e,tp,eg,ep,ev,re,r,rp)
	local tc=e:GetHandler()
	if not tc:IsRelateToEffect(e) then return end
	-- Add GroomRitualBeast, RitualBeast, and E.R.A tags
	local e1=Effect.CreateEffect(tc)
	e1:SetType(EFFECT_TYPE_SINGLE)
	e1:SetCode(EFFECT_ADD_SETCODE)
	e1:SetValue(SET_GROOM_RITUAL_BEAST)
	e1:SetReset(RESET_EVENT+RESETS_STANDARD)
	tc:RegisterEffect(e1)
	local e2=e1:Clone()
	e2:SetValue(SET_RITUAL_BEAST)
	tc:RegisterEffect(e2)
	if Era.GrantEra then Era.GrantEra(tc) end
	local opp=1-tc:GetControler()
	Era.NotifyCards(opp,tc,{tc})
	Stage.Notify("duel:59670:ride",opp,Era.OriginCode(tc),300,1,Era.OriginOwner(tc),Era.OriginCode(tc))
	if tc:IsControlerCanBeChanged() then
		Duel.GetControl(tc,opp)
	end
	if Duel.IsExistingMatchingCard(s.erafilter,opp,LOCATION_DECK+LOCATION_GRAVE,0,1,nil) then
		Duel.Hint(HINT_SELECTMSG,opp,HINTMSG_ATOHAND)
		local g=Duel.SelectMatchingCard(opp,s.erafilter,opp,LOCATION_DECK+LOCATION_GRAVE,0,1,1,nil)
		if #g>0 then
			Duel.SendtoHand(g,nil,REASON_EFFECT)
			Duel.ConfirmCards(1-opp,g)
		end
	end
end
