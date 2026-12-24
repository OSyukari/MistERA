-- Climax Magic Laboratory (79810)
-- JP 79810_絶頂魔導研究所.ERB
local s,id=GetID()
local SET_CLIMAX_MAGIC=SET_CLIMAX_MAGIC or 0xe65

function s.initial_effect(c)
	c:EnableCounterPermit(0x1,LOCATION_FZONE)
	-- ①: Activate; optionally banish 1 Female card from hand/Deck/EX/opp GY face-down as Mana Storage Tank
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_REMOVE)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
	-- ②: Each time either player resolves an E.R.A Spell/Trap from hand (except Pendulum), place 1 Spell Counter on this card
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e2:SetCode(EVENT_CHAIN_SOLVED)
	e2:SetRange(LOCATION_FZONE)
	e2:SetCondition(function(e,tp,eg,ep,ev,re) return Era.ClimaxMagic.IsEraSTFromHand(re) end)
	e2:SetOperation(s.ctop)
	c:RegisterEffect(e2)
	-- ③: Destroy replace for Climax Magic cards you control (effect destruction) by removing 1 Spell Counter
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_CONTINUOUS+EFFECT_TYPE_FIELD)
	e3:SetCode(EFFECT_DESTROY_REPLACE)
	e3:SetRange(LOCATION_FZONE)
	e3:SetTarget(s.reptg)
	e3:SetValue(s.repval)
	e3:SetOperation(s.repop)
	c:RegisterEffect(e3)
	-- ④: Ignition: SS any number of differently-named monster cards with Spell Counters from S/T Zone and move their counters here
	local e4=Effect.CreateEffect(c)
	e4:SetDescription(aux.Stringid(id,1))
	e4:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_COUNTER)
	e4:SetType(EFFECT_TYPE_IGNITION)
	e4:SetRange(LOCATION_FZONE)
	e4:SetCountLimit(1,id+100000)
	e4:SetTarget(s.sptg)
	e4:SetOperation(s.spop)
	c:RegisterEffect(e4)
end

function s.tankfilter(c)
	return Era.IsFemale(c) and c:IsAbleToRemove(c:GetControler(),POS_FACEDOWN)
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) then return end
	local g=Duel.GetMatchingGroup(aux.NecroValleyFilter(s.tankfilter),tp,LOCATION_HAND+LOCATION_DECK+LOCATION_EXTRA,LOCATION_GRAVE,nil)
	if #g>0 and Duel.SelectYesNo(tp,aux.Stringid(id,2)) then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
		local tc=g:Select(tp,1,1,nil):GetFirst()
		if tc then
			local code,owner=Era.OriginCode(tc),Era.OriginOwner(tc)
			if Duel.Remove(tc,POS_FACEDOWN,REASON_EFFECT)>0 then
				c:RegisterFlagEffect(id,RESET_EVENT+RESETS_STANDARD,EFFECT_FLAG_CANNOT_DISABLE,1,code)
				c:RegisterFlagEffect(id+200000,RESET_EVENT+RESETS_STANDARD,EFFECT_FLAG_CANNOT_DISABLE,1,owner)
				Era.NotifyCards(tp,nil,{tc})
				Stage.Notify("duel:79810:tank_absorb",tp,id,1,1,owner,code)
			end
		end
	end
end

function s.ctop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:AddCounter(0x1,1) then return end
	if c:GetFlagEffect(id)>0 then
		local code=c:GetFlagEffectLabel(id)
		local owner=c:GetFlagEffectLabel(id+200000)
		Stage.Notify("duel:79810:tank_pulse",tp,id,c:GetCounter(0x1),1,owner,code)
	end
end

function s.repfilter(c,tp)
	return c:IsFaceup() and c:IsControler(tp) and c:IsOnField() and c:IsSetCard(SET_CLIMAX_MAGIC)
		and c:IsReason(REASON_EFFECT) and not c:IsReason(REASON_REPLACE)
end
function s.reptg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then
		return eg:IsExists(s.repfilter,1,nil,tp) and c:IsCanRemoveCounter(tp,0x1,1,REASON_EFFECT)
	end
	return Duel.SelectEffectYesNo(tp,c,96)
end
function s.repval(e,c)
	return s.repfilter(c,e:GetHandlerPlayer())
end
function s.repop(e,tp,eg,ep,ev,re,r,rp)
	e:GetHandler():RemoveCounter(tp,0x1,1,REASON_EFFECT)
end

function s.spfilter(c,e,tp)
	return c:IsFaceup() and c:IsOriginalType(TYPE_MONSTER) and c:GetCounter(0x1)>0
		and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function s.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then
		return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
			and Duel.IsExistingMatchingCard(s.spfilter,tp,LOCATION_SZONE,0,1,nil,e,tp)
	end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_SZONE)
end
function s.spop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) then return end
	local ft=Duel.GetLocationCount(tp,LOCATION_MZONE)
	if ft<=0 then return end
	local g=Duel.GetMatchingGroup(s.spfilter,tp,LOCATION_SZONE,0,nil,e,tp)
	if #g==0 then return end
	local maxc=math.min(ft,g:GetClassCount(Card.GetCode))
	if Duel.IsPlayerAffectedByEffect(tp,59822133) then maxc=1 end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local sg=g:SelectSubGroup(tp,aux.dncheck,false,1,maxc)
	if not sg or #sg==0 then return end
	local total=0
	for tc in aux.Next(sg) do
		total=total+tc:GetCounter(0x1)
	end
	if Duel.SpecialSummon(sg,0,tp,tp,false,false,POS_FACEUP)>0 and total>0 then
		c:AddCounter(0x1,total)
	end
end
