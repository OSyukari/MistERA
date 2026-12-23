--E.R.A.ShadDOLL.Pulsate
function c79530.initial_effect(c)
	c:EnableCounterPermit(COUNTER_MAGIC_STONE)
	c:SetCounterLimit(COUNTER_MAGIC_STONE,30)
	--Activate
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_ACTIVATE)
	e0:SetCode(EVENT_FREE_CHAIN)
	c:RegisterEffect(e0)
	--①a non-"Shaddoll" monsters you control: effects negated
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_FIELD)
	e1:SetCode(EFFECT_DISABLE)
	e1:SetRange(LOCATION_FZONE)
	e1:SetTargetRange(LOCATION_MZONE,0)
	e1:SetTarget(c79530.nonshad)
	c:RegisterEffect(e1)
	--①b non-"Shaddoll" female monsters you control: renamed 179530, treated as ShadDOLL, DARK Spellcaster Lv4
	local e1f1=Effect.CreateEffect(c)
	e1f1:SetType(EFFECT_TYPE_FIELD)
	e1f1:SetCode(EFFECT_CHANGE_CODE)
	e1f1:SetRange(LOCATION_FZONE)
	e1f1:SetTargetRange(LOCATION_MZONE,0)
	e1f1:SetTarget(c79530.nonshad_female)
	e1f1:SetValue(179530)
	c:RegisterEffect(e1f1)
	local touch=e1f1:Clone()
	touch:SetTarget(function(e,tc)
		return c79530.nonshad_female(e,tc) and Era.OriginCode(tc)~=9990
	end)
	Era.ContinuousTouch(c,touch)
	local e1f2=e1f1:Clone()
	e1f2:SetCode(EFFECT_ADD_SETCODE)
	e1f2:SetValue(SET_SHADDOLL_ERA)
	c:RegisterEffect(e1f2)
	local e1f3=e1f1:Clone()
	e1f3:SetCode(EFFECT_CHANGE_ATTRIBUTE)
	e1f3:SetValue(ATTRIBUTE_DARK)
	c:RegisterEffect(e1f3)
	local e1f4=e1f1:Clone()
	e1f4:SetCode(EFFECT_CHANGE_RACE)
	e1f4:SetValue(RACE_SPELLCASTER)
	c:RegisterEffect(e1f4)
	local e1f5=e1f1:Clone()
	e1f5:SetCode(EFFECT_CHANGE_LEVEL)
	e1f5:SetValue(4)
	c:RegisterEffect(e1f5)
	--①c non-"Shaddoll" non-female monsters you control: ATK/DEF become 0
	local e1m1=Effect.CreateEffect(c)
	e1m1:SetType(EFFECT_TYPE_FIELD)
	e1m1:SetCode(EFFECT_SET_ATTACK_FINAL)
	e1m1:SetRange(LOCATION_FZONE)
	e1m1:SetTargetRange(LOCATION_MZONE,0)
	e1m1:SetTarget(c79530.nonshad_nonfemale)
	e1m1:SetValue(0)
	c:RegisterEffect(e1m1)
	local e1m2=e1m1:Clone()
	e1m2:SetCode(EFFECT_SET_DEFENSE_FINAL)
	c:RegisterEffect(e1m2)
	--①d enslaved female (179530) inflicts battle damage to female opponent duelist: slave_torment event
	local e1d=Effect.CreateEffect(c)
	e1d:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e1d:SetCode(EVENT_BATTLE_DAMAGE)
	e1d:SetRange(LOCATION_FZONE)
	e1d:SetCondition(c79530.slavedmgcon)
	e1d:SetOperation(c79530.slavedmgop)
	c:RegisterEffect(e1d)
	--②a each time you activate a "Shaddoll" monster effect: +1 Magic Stone Counter (max 30)
	local e2a=Effect.CreateEffect(c)
	e2a:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e2a:SetCode(EVENT_CHAINING)
	e2a:SetRange(LOCATION_FZONE)
	e2a:SetCondition(c79530.ctcon)
	e2a:SetOperation(c79530.ctop)
	c:RegisterEffect(e2a)
	--②b female "ShadDOLL" monsters you control gain 300 ATK per Magic Stone Counter
	local e2b=Effect.CreateEffect(c)
	e2b:SetType(EFFECT_TYPE_FIELD)
	e2b:SetCode(EFFECT_UPDATE_ATTACK)
	e2b:SetRange(LOCATION_FZONE)
	e2b:SetTargetRange(LOCATION_MZONE,0)
	e2b:SetTarget(c79530.shaddoll_female)
	e2b:SetValue(c79530.atkval)
	c:RegisterEffect(e2b)
	--②c 27+ Magic Stone Counters: female "ShadDOLL" monsters you control are unaffected by opponent's card effects
	local e2c=Effect.CreateEffect(c)
	e2c:SetType(EFFECT_TYPE_FIELD)
	e2c:SetCode(EFFECT_IMMUNE_EFFECT)
	e2c:SetRange(LOCATION_FZONE)
	e2c:SetTargetRange(LOCATION_MZONE,0)
	e2c:SetCondition(c79530.immcon)
	e2c:SetTarget(c79530.shaddoll_female)
	e2c:SetValue(c79530.immval)
	c:RegisterEffect(e2c)
	--③ Ignition (HOPT): remove 3 Magic Stone Counters; banish opp duelist copy + 1 monster from opp Deck/ED face-down, then optionally SS 1 female from opp GY/banishment
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(79530,0))
	e3:SetCategory(CATEGORY_REMOVE+CATEGORY_SPECIAL_SUMMON)
	e3:SetType(EFFECT_TYPE_IGNITION)
	e3:SetRange(LOCATION_FZONE)
	e3:SetCountLimit(1,79530)
	e3:SetCondition(c79530.spcon)
	e3:SetCost(c79530.spcost)
	e3:SetTarget(c79530.sptg)
	e3:SetOperation(c79530.spop)
	c:RegisterEffect(e3)
	--④ your Standby Phase (HOPT): shuffle up to 3 GY/banished "Shaddoll" cards into Deck/ED, then optionally place 1 opp GY/banished non-ED card on top of opp Deck
	local e4=Effect.CreateEffect(c)
	e4:SetDescription(aux.Stringid(79530,1))
	e4:SetCategory(CATEGORY_TODECK)
	e4:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e4:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e4:SetCode(EVENT_PHASE+PHASE_STANDBY)
	e4:SetRange(LOCATION_FZONE)
	e4:SetCountLimit(1,79530+100)
	e4:SetCondition(c79530.tdcon)
	e4:SetTarget(c79530.tdtg)
	e4:SetOperation(c79530.tdop)
	c:RegisterEffect(e4)
	--End Phase reaction on enslaved female or El Shaddoll Meshachrer (32467459)
	local e5=Effect.CreateEffect(c)
	e5:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e5:SetCode(EVENT_PHASE+PHASE_END)
	e5:SetRange(LOCATION_FZONE)
	e5:SetCountLimit(1)
	e5:SetOperation(c79530.reactop)
	c:RegisterEffect(e5)
end
function c79530.nonshad(e,c)
	return c:IsFaceup() and not c:IsOriginalSetCard(SET_SHADDOLL)
end
function c79530.nonshad_female(e,c)
	return c:IsFaceup() and not c:IsOriginalSetCard(SET_SHADDOLL) and Era.IsFemale(c)
end
function c79530.nonshad_nonfemale(e,c)
	return c:IsFaceup() and not c:IsOriginalSetCard(SET_SHADDOLL) and not Era.IsFemale(c)
end
function c79530.shaddoll_female(e,c)
	return c:IsFaceup() and Era.IsShadDOLL(c) and Era.IsFemale(c)
end
function c79530.slavedmgcon(e,tp,eg,ep,ev,re,r,rp)
	if ep==tp or ev<=0 or not Era.IsFemaleOpponentDuelist(tp) then return false end
	local a=Duel.GetAttacker()
	return a and a:IsControler(tp) and a:IsFaceup() and a:IsCode(179530) and Era.IsFemale(a)
end
function c79530.slavedmgop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local a=Duel.GetAttacker()
	-- Optional frame bit 0 marks a female monster originally owned by the opponent (ERB L505).
	Era.Trigger(c,"slave_torment",nil,ev,a,nil,a:GetOwner()~=tp and 1 or nil)
end
function c79530.ctcon(e,tp,eg,ep,ev,re,r,rp)
	return rp==tp and re:IsActiveType(TYPE_MONSTER) and re:GetHandler():IsSetCard(SET_SHADDOLL)
end
function c79530.ctop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if c:GetCounter(COUNTER_MAGIC_STONE)<30 then
		c:AddCounter(COUNTER_MAGIC_STONE,1)
	end
end
function c79530.atkval(e,c)
	return e:GetHandler():GetCounter(COUNTER_MAGIC_STONE)*300
end
function c79530.immcon(e)
	return e:GetHandler():GetCounter(COUNTER_MAGIC_STONE)>=27
end
function c79530.immval(e,te)
	return te:GetOwnerPlayer()~=e:GetHandlerPlayer()
end
function c79530.spcon(e,tp,eg,ep,ev,re,r,rp)
	return Era.IsFemaleOpponentDuelist(tp)
end
function c79530.spcost(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsCanRemoveCounter(tp,COUNTER_MAGIC_STONE,3,REASON_COST) end
	c:RemoveCounter(tp,COUNTER_MAGIC_STONE,3,REASON_COST)
end
function c79530.rmfilter(c,tp)
	return c:IsType(TYPE_MONSTER) and c:IsAbleToRemove(tp,POS_FACEDOWN)
end
function c79530.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(c79530.rmfilter,tp,0,LOCATION_DECK+LOCATION_EXTRA,1,nil,tp) end
	Duel.SetOperationInfo(0,CATEGORY_REMOVE,nil,1,1-tp,LOCATION_DECK+LOCATION_EXTRA)
end
function c79530.opp_female_sp(c,e,tp)
	return (c:IsLocation(LOCATION_GRAVE) or c:IsFaceup()) and c:IsType(TYPE_MONSTER) and Era.IsFemale(c)
		and c:IsCanBeSpecialSummoned(e,0,tp,true,false,POS_FACEUP_ATTACK)
end
function c79530.spop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	--Generate opponent duelist's card into opponent's Banished zone
	local dcode=Era.DuelistCode(1-tp)
	if dcode>0 then
		local dc=Duel.CreateToken(1-tp,dcode)
		if dc then
			Duel.Remove(dc,POS_FACEUP,REASON_EFFECT)
		end
	end
	--Banish 1 monster from opponent's Deck or Extra Deck face-down
	local rg=Duel.GetMatchingGroup(c79530.rmfilter,tp,0,LOCATION_DECK+LOCATION_EXTRA,nil,tp)
	if #rg>0 then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
		local sg=rg:Select(tp,1,1,nil)
		Duel.Remove(sg,POS_FACEDOWN,REASON_EFFECT)
	end
	--Optionally Special Summon 1 female monster from opponent's GY or banishment to your field in Attack Position
	if Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.IsExistingMatchingCard(c79530.opp_female_sp,tp,0,LOCATION_GRAVE+LOCATION_REMOVED,1,nil,e,tp)
		and Duel.SelectYesNo(tp,aux.Stringid(79530,2)) then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
		local spg=Duel.SelectMatchingCard(tp,c79530.opp_female_sp,tp,0,LOCATION_GRAVE+LOCATION_REMOVED,1,1,nil,e,tp)
		local tc=spg:GetFirst()
		if tc and Duel.SpecialSummon(tc,0,tp,tp,true,false,POS_FACEUP_ATTACK)>0 then
			Era.Trigger(c,"pulsate",tc,c:GetCounter(COUNTER_MAGIC_STONE),c)
		end
	end
end
function c79530.tdcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.GetTurnPlayer()==tp
end
function c79530.tdfilter(c)
	return (c:IsLocation(LOCATION_GRAVE) or c:IsFaceup()) and c:IsSetCard(SET_SHADDOLL) and c:IsAbleToDeck()
end
function c79530.tdtg(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsControler(tp) and chkc:IsLocation(LOCATION_GRAVE+LOCATION_REMOVED) and c79530.tdfilter(chkc) end
	if chk==0 then return Duel.IsExistingTarget(c79530.tdfilter,tp,LOCATION_GRAVE+LOCATION_REMOVED,0,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
	local g=Duel.SelectTarget(tp,c79530.tdfilter,tp,LOCATION_GRAVE+LOCATION_REMOVED,0,1,3,nil)
	Duel.SetOperationInfo(0,CATEGORY_TODECK,g,#g,0,0)
end
function c79530.topfilter(c)
	return (c:IsLocation(LOCATION_GRAVE) or c:IsFaceup())
		and not c:IsType(TYPE_FUSION+TYPE_SYNCHRO+TYPE_XYZ+TYPE_LINK) and c:IsAbleToDeck()
end
function c79530.tdop(e,tp,eg,ep,ev,re,r,rp)
	local tg=Duel.GetChainInfo(0,CHAININFO_TARGET_CARDS):Filter(Card.IsRelateToEffect,nil,e)
	if #tg==0 then return end
	if Duel.SendtoDeck(tg,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)>0
		and Duel.IsExistingMatchingCard(c79530.topfilter,tp,0,LOCATION_GRAVE+LOCATION_REMOVED,1,nil)
		and Duel.SelectYesNo(tp,aux.Stringid(79530,3)) then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
		local og=Duel.SelectMatchingCard(tp,c79530.topfilter,tp,0,LOCATION_GRAVE+LOCATION_REMOVED,1,1,nil)
		if #og>0 then
			Duel.SendtoDeck(og,nil,SEQ_DECKTOP,REASON_EFFECT)
		end
	end
end
function c79530.reactfilter(c)
	return c:IsFaceup() and ((c:IsCode(179530) and Era.IsFemale(c) and Era.OriginCode(c)~=9990) or c:IsCode(32467459))
end
function c79530.reactop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local g=Duel.GetMatchingGroup(c79530.reactfilter,tp,LOCATION_MZONE,0,nil)
	if #g==0 then return end
	for tc in aux.Next(g) do
		-- S1-B1 (captives, ERB L680-707) & S1-B2 (Meshachrer 32467459, ERB L639-672 + 特殊テキスト).
		-- Captives roll 1/6 independently; Meshachrer queries replay-safe Era.Get for the (obedience, strength) threshold.
		local captive=not tc:IsCode(32467459)
		local before=c:GetCounter(COUNTER_MAGIC_STONE)
		local shouldGain=captive and (Duel.GetRandomNumber(1,6)==1)
			or (not captive and Era.Get("pulsate_meshachrer_counter",tp,32467459)>=1)
		if shouldGain and before<30 then
			c:AddCounter(COUNTER_MAGIC_STONE,1)
		end
		local after=c:GetCounter(COUNTER_MAGIC_STONE)
		-- Optional frame: bit 0 identifies a captive, bit 1 confirms a counter actually landed.
		local frame=captive and (after>before and 3 or 1) or (after>before and 2 or nil)
		Era.Trigger(c,"reaction",tc,after,c,nil,frame)
	end
end
