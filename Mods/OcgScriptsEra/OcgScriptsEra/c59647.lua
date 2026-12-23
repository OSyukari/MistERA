--AliVe♡Twins Ki-sikil & Lil-la (eraOCG2 59647)
local s,id=c59647,59647
function s.initial_effect(c)
	--Cannot be Special Summoned
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_SINGLE)
	e0:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
	e0:SetCode(EFFECT_SPSUMMON_CONDITION)
	e0:SetValue(aux.FALSE)
	c:RegisterEffect(e0)
	--① From Extra Deck: if both 59645 & 59646 are in your S/T Zone, Tribute 1 Lv2 Ki-sikil + 1 Lv2 Lil-la -> SS 159647 Token
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_TOKEN)
	e1:SetType(EFFECT_TYPE_QUICK_O)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetRange(LOCATION_EXTRA)
	e1:SetCountLimit(1,id)
	e1:SetCondition(s.tkcon)
	e1:SetCost(s.tkcost)
	e1:SetTarget(s.tktg)
	e1:SetOperation(s.tkop)
	c:RegisterEffect(e1)
	--② End Phase: if neither 59645 nor 59646 is in your S/T Zone or Extra Deck, banish self from Extra Deck -> shuffle up to 6 Live☆Twin monsters from GY/Banished
	local e2=Effect.CreateEffect(c)
	e2:SetCategory(CATEGORY_TODECK)
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e2:SetProperty(EFFECT_FLAG_SET_AVAILABLE)
	e2:SetCode(EVENT_PHASE+PHASE_END)
	e2:SetRange(LOCATION_EXTRA)
	e2:SetCountLimit(1)
	e2:SetCondition(s.tdcon)
	e2:SetCost(s.tdcost)
	e2:SetTarget(s.tdtg)
	e2:SetOperation(s.tdop)
	c:RegisterEffect(e2)
end
function s.stcheck(tp,code)
	return Duel.IsExistingMatchingCard(function(tc) return tc:IsFaceup() and tc:IsCode(code) end,tp,LOCATION_SZONE,0,1,nil)
end
function s.tkcon(e,tp,eg,ep,ev,re,r,rp)
	local ph=Duel.GetCurrentPhase()
	return Duel.GetTurnPlayer()==tp and (ph==PHASE_MAIN1 or ph==PHASE_MAIN2)
		and Duel.GetCurrentChain()==0
		and s.stcheck(tp,59645) and s.stcheck(tp,59646)
end
function s.kifilter(c)
	return c:IsFaceup() and c:IsLevel(2) and c:IsSetCard(SET_KISIKIL) and c:IsReleasable()
end
function s.lilfilter(c)
	return c:IsFaceup() and c:IsLevel(2) and c:IsSetCard(SET_LILLA) and c:IsReleasable()
end
function s.checkpair(g,tp)
	return g:IsExists(s.kifilter,1,nil) and g:IsExists(s.lilfilter,1,nil)
		and Duel.GetMZoneCount(tp,g)>0
end
function s.tkcost(e,tp,eg,ep,ev,re,r,rp,chk)
	local g=Duel.GetMatchingGroup(function(c) return s.kifilter(c) or s.lilfilter(c) end,tp,LOCATION_MZONE,0,nil)
	if chk==0 then return g:CheckSubGroup(s.checkpair,2,2,tp) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_RELEASE)
	local sg=g:SelectSubGroup(tp,s.checkpair,false,2,2,tp)
	Duel.Release(sg,REASON_COST)
end
function s.tktg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsPlayerCanSpecialSummonMonster(tp,159647,SET_ALIVE,TYPES_TOKEN_MONSTER,2200,0,2,RACE_CYBERSE,ATTRIBUTE_DARK) end
	Duel.SetOperationInfo(0,CATEGORY_TOKEN,nil,1,0,0)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,0,0)
end
function s.tkop(e,tp,eg,ep,ev,re,r,rp)
	if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	if not Duel.IsPlayerCanSpecialSummonMonster(tp,159647,SET_ALIVE,TYPES_TOKEN_MONSTER,2200,0,2,RACE_CYBERSE,ATTRIBUTE_DARK) then return end
	local c=e:GetHandler()
	local token=Duel.CreateToken(tp,159647)
	if Duel.SpecialSummonStep(token,0,tp,tp,false,false,POS_FACEUP) then
		--① Can attack directly
		local e1=Effect.CreateEffect(c)
		e1:SetType(EFFECT_TYPE_SINGLE)
		e1:SetCode(EFFECT_DIRECT_ATTACK)
		e1:SetReset(RESET_EVENT+RESETS_STANDARD)
		token:RegisterEffect(e1,true)
		--Direct attack sex event (JP 159647 L387-397 攻撃後強制誘発: phantom full-body caress on opponent duelist)
		local e1b=Effect.CreateEffect(c)
		e1b:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_CONTINUOUS)
		e1b:SetCode(EVENT_BATTLED)
		e1b:SetCondition(function(e,tp) return Duel.GetAttacker()==e:GetHandler() and Duel.GetAttackTarget()==nil end)
		e1b:SetOperation(function(e,tp)
			Era.NotifyCards(tp,e:GetHandler(),nil,59647)
			Stage.Notify("duel:59647:phantom",tp,59647,400,0)
		end)
		e1b:SetReset(RESET_EVENT+RESETS_STANDARD)
		token:RegisterEffect(e1b,true)
		--② Destroyed at the end of the Battle Phase
		local e2=Effect.CreateEffect(c)
		e2:SetCategory(CATEGORY_DESTROY)
		e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F)
		e2:SetCode(EVENT_PHASE+PHASE_BATTLE)
		e2:SetRange(LOCATION_MZONE)
		e2:SetCountLimit(1)
		e2:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
			if chk==0 then return true end
			Duel.SetOperationInfo(0,CATEGORY_DESTROY,e:GetHandler(),1,0,0)
		end)
		e2:SetOperation(function(e,tp,eg,ep,ev,re,r,rp)
			local tc=e:GetHandler()
			if tc:IsRelateToEffect(e) then Duel.Destroy(tc,REASON_EFFECT) end
		end)
		e2:SetReset(RESET_EVENT+RESETS_STANDARD)
		token:RegisterEffect(e2,true)
		--③ If destroyed: mill 5, then add 1 "AliVe♡Twin" or "Live♥Do" Spell/Trap from GY to hand
		--Registered as a field trigger on tp because TYPE_TOKEN vanishes on leaving field.
		local e3=Effect.CreateEffect(c)
		e3:SetCategory(CATEGORY_DECKDES+CATEGORY_TOHAND)
		e3:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
		e3:SetProperty(EFFECT_FLAG_DELAY)
		e3:SetCode(EVENT_DESTROYED)
		e3:SetLabelObject(token)
		e3:SetCondition(function(e,tp,eg,ep,ev,re,r,rp)
			local tk=e:GetLabelObject()
			if tk and eg:IsContains(tk) then
				e:Reset()
				return true
			end
			return false
		end)
		e3:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
			if chk==0 then return Duel.IsPlayerCanDiscardDeck(tp,5) end
			Duel.SetOperationInfo(0,CATEGORY_DECKDES,nil,0,tp,5)
		end)
		e3:SetOperation(function(e,tp,eg,ep,ev,re,r,rp)
			-- JP 159647 L375 & L384: narration-only cues before mill and after recovery.
			Era.Trigger(c,"destroy_open",nil,0,c,tp)
			if Duel.DiscardDeck(tp,5,REASON_EFFECT)>0 then
				local g=Duel.GetMatchingGroup(aux.NecroValleyFilter(function(tc)
					return (tc:IsSetCard(SET_ALIVE) or tc:IsSetCard(SET_LIVEDO)) and tc:IsType(TYPE_SPELL+TYPE_TRAP) and tc:IsAbleToHand()
				end),tp,LOCATION_GRAVE,0,nil)
				if #g>0 then
					Duel.BreakEffect()
					Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
					local sg=g:Select(tp,1,1,nil)
					Duel.SendtoHand(sg,nil,REASON_EFFECT)
					Duel.ConfirmCards(1-tp,sg)
				end
			end
			Era.Trigger(c,"destroy_close",nil,0,c,tp)
		end)
		Duel.RegisterEffect(e3,tp)
	end
	Duel.SpecialSummonComplete()
	-- JP 59647 L220: narration-only phantom arrival cue.
	Era.Trigger(c,"summon",token,0)
end
function s.tdcon(e,tp,eg,ep,ev,re,r,rp)
	return not Duel.IsExistingMatchingCard(Card.IsCode,tp,LOCATION_SZONE+LOCATION_EXTRA,0,1,nil,59645)
		and not Duel.IsExistingMatchingCard(Card.IsCode,tp,LOCATION_SZONE+LOCATION_EXTRA,0,1,nil,59646)
end
function s.tdcost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return e:GetHandler():IsAbleToRemoveAsCost() end
	Duel.Remove(e:GetHandler(),POS_FACEUP,REASON_COST)
end
function s.tdfilter(c)
	return c:IsSetCard(SET_LIVE_TWIN) and c:IsType(TYPE_MONSTER) and (c:IsLocation(LOCATION_GRAVE) or c:IsFaceup()) and c:IsAbleToDeck()
end
function s.tdtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.tdfilter,tp,LOCATION_GRAVE+LOCATION_REMOVED,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TODECK,nil,1,tp,LOCATION_GRAVE+LOCATION_REMOVED)
end
function s.tdop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(s.tdfilter),tp,LOCATION_GRAVE+LOCATION_REMOVED,0,1,6,nil)
	if #g>0 then
		Duel.SendtoDeck(g,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)
	end
end
