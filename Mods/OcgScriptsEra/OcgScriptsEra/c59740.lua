--緋劇竜ルベリオン (Lubellion the Crimson Dramaturge Dragon)
function c59740.initial_effect(c)
	c:EnableReviveLimit()
	c:SetUniqueOnField(1,0,59740)
	aux.AddFusionProcFunFunRep(c,Era.IsAluber,c59740.matfilter,1,4,true)
	--① Cannot be used as Fusion/Synchro/Xyz/Link material, cannot be targeted by opponent's card effects
	local e1a=Effect.CreateEffect(c)
	e1a:SetType(EFFECT_TYPE_SINGLE)
	e1a:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
	e1a:SetCode(EFFECT_CANNOT_BE_FUSION_MATERIAL)
	e1a:SetValue(1)
	c:RegisterEffect(e1a)
	local e1b=e1a:Clone()
	e1b:SetCode(EFFECT_CANNOT_BE_SYNCHRO_MATERIAL)
	c:RegisterEffect(e1b)
	local e1c=e1a:Clone()
	e1c:SetCode(EFFECT_CANNOT_BE_XYZ_MATERIAL)
	c:RegisterEffect(e1c)
	local e1d=e1a:Clone()
	e1d:SetCode(EFFECT_CANNOT_BE_LINK_MATERIAL)
	c:RegisterEffect(e1d)
	local e1e=Effect.CreateEffect(c)
	e1e:SetType(EFFECT_TYPE_SINGLE)
	e1e:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e1e:SetRange(LOCATION_MZONE)
	e1e:SetCode(EFFECT_CANNOT_BE_EFFECT_TARGET)
	e1e:SetValue(aux.tgoval)
	c:RegisterEffect(e1e)
	--② Opponent's turn (Quick Effect, once per Chain): return 1 LIGHT Spellcaster Female from GY/Banished to Deck/Extra; negate 1 opp monster & banish it in End Phase
	local e2=Effect.CreateEffect(c)
	e2:SetCategory(CATEGORY_TODECK+CATEGORY_DISABLE)
	e2:SetType(EFFECT_TYPE_QUICK_O)
	e2:SetCode(EVENT_FREE_CHAIN)
	e2:SetRange(LOCATION_MZONE)
	e2:SetCountLimit(1,0,EFFECT_COUNT_CODE_CHAIN)
	e2:SetCondition(c59740.negcon)
	e2:SetTarget(c59740.negtg)
	e2:SetOperation(c59740.negop)
	c:RegisterEffect(e2)
	--③ Main Phase (HOPT), in GY: send 1 LIGHT Spellcaster Female each from Hand, Deck, and Extra Deck to GY; Fusion Summon this card from GY
	local e3=Effect.CreateEffect(c)
	e3:SetCategory(CATEGORY_TOGRAVE+CATEGORY_SPECIAL_SUMMON)
	e3:SetType(EFFECT_TYPE_IGNITION)
	e3:SetRange(LOCATION_GRAVE)
	e3:SetCountLimit(1,59740+201000000)
	e3:SetTarget(c59740.revtg)
	e3:SetOperation(c59740.revop)
	c:RegisterEffect(e3)
	-- CARD_REACTION_EFFECT runs on either turn, independently of how this card entered play.
	for _,phase in ipairs({PHASE_BATTLE_START,PHASE_MAIN2,PHASE_END}) do
		local reaction=Effect.CreateEffect(c)
		reaction:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
		reaction:SetCode(EVENT_PHASE_START+phase)
		reaction:SetRange(LOCATION_MZONE)
		reaction:SetOperation(function(e) Era.LubellionReaction(e:GetHandler()) end)
		c:RegisterEffect(reaction)
	end
end
function c59740.matfilter(c)
	return c:IsRace(RACE_SPELLCASTER) and c:IsAttribute(ATTRIBUTE_LIGHT) and Era.IsFemale(c)
end
function c59740.negcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.GetTurnPlayer()==1-tp
end
function c59740.tdfilter(c)
	return c:IsType(TYPE_MONSTER) and c59740.matfilter(c) and c:IsAbleToDeck()
end
function c59740.negtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(c59740.tdfilter,tp,LOCATION_GRAVE+LOCATION_REMOVED,0,1,nil)
		and Duel.IsExistingMatchingCard(Card.IsFaceup,tp,0,LOCATION_MZONE,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TODECK,nil,1,tp,LOCATION_GRAVE+LOCATION_REMOVED)
	Duel.SetOperationInfo(0,CATEGORY_DISABLE,nil,1,1-tp,LOCATION_MZONE)
end
function c59740.negop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(c59740.tdfilter),tp,LOCATION_GRAVE+LOCATION_REMOVED,0,1,1,nil)
	if #g>0 and Duel.SendtoDeck(g,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)>0 then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DISABLE)
		local og=Duel.SelectMatchingCard(tp,Card.IsFaceup,tp,0,LOCATION_MZONE,1,1,nil)
		local tc=og:GetFirst()
		if tc then
			local e1=Effect.CreateEffect(c)
			e1:SetType(EFFECT_TYPE_SINGLE)
			e1:SetCode(EFFECT_DISABLE)
			e1:SetReset(RESET_EVENT+RESETS_STANDARD)
			tc:RegisterEffect(e1)
			local e2=Effect.CreateEffect(c)
			e2:SetType(EFFECT_TYPE_SINGLE)
			e2:SetCode(EFFECT_DISABLE_EFFECT)
			e2:SetValue(RESET_TURN_SET)
			e2:SetReset(RESET_EVENT+RESETS_STANDARD)
			tc:RegisterEffect(e2)
			local e3=Effect.CreateEffect(c)
			e3:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
			e3:SetCode(EVENT_PHASE+PHASE_END)
			e3:SetCountLimit(1)
			e3:SetLabelObject(tc)
			e3:SetCondition(function(e) return e:GetLabelObject():IsLocation(LOCATION_MZONE) end)
			e3:SetOperation(function(e) Duel.Remove(e:GetLabelObject(),POS_FACEUP,REASON_EFFECT) end)
			e3:SetReset(RESET_PHASE+PHASE_END)
			Duel.RegisterEffect(e3,tp)
		end
	end
end
function c59740.tgfilter(c)
	return c:IsType(TYPE_MONSTER) and c59740.matfilter(c) and c:IsAbleToGrave()
end
function c59740.revtg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and c:IsCanBeSpecialSummoned(e,SUMMON_TYPE_FUSION,tp,true,true)
		and Duel.IsExistingMatchingCard(c59740.tgfilter,tp,LOCATION_HAND,0,1,nil)
		and Duel.IsExistingMatchingCard(c59740.tgfilter,tp,LOCATION_DECK,0,1,nil)
		and Duel.IsExistingMatchingCard(c59740.tgfilter,tp,LOCATION_EXTRA,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOGRAVE,nil,3,tp,LOCATION_HAND+LOCATION_DECK+LOCATION_EXTRA)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,0,0)
end
function c59740.revop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	if not (Duel.IsExistingMatchingCard(c59740.tgfilter,tp,LOCATION_HAND,0,1,nil)
		and Duel.IsExistingMatchingCard(c59740.tgfilter,tp,LOCATION_DECK,0,1,nil)
		and Duel.IsExistingMatchingCard(c59740.tgfilter,tp,LOCATION_EXTRA,0,1,nil)) then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local g1=Duel.SelectMatchingCard(tp,c59740.tgfilter,tp,LOCATION_HAND,0,1,1,nil)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local g2=Duel.SelectMatchingCard(tp,c59740.tgfilter,tp,LOCATION_DECK,0,1,1,nil)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local g3=Duel.SelectMatchingCard(tp,c59740.tgfilter,tp,LOCATION_EXTRA,0,1,1,nil)
	g1:Merge(g2)
	g1:Merge(g3)
	if Duel.SendtoGrave(g1,REASON_EFFECT)==3 then
		if Duel.SpecialSummon(c,SUMMON_TYPE_FUSION,tp,tp,true,true,POS_FACEUP)>0 then
			c:CompleteProcedure()
		end
	end
end
