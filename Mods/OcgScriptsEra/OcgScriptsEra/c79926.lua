-- 79926 Live Change.alc (生着替.alc)
local s,id=GetID()
local SET_DOT_ALC=SET_DOT_ALC or 0xe3b
local function isEra(c) return Era.IsEraCard(c) or c:IsSetCard(SET_DOT_ALC) end

function s.initial_effect(c)
	-- ① Activate: add 1 ".alc" Equip Spell from Deck to hand, then optionally send E.R.A Equip Spells from hand/field to GY to SS 1 ".alc" Link Monster with Link Rating == count sent
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_TOHAND+CATEGORY_SEARCH+CATEGORY_TOGRAVE+CATEGORY_SPECIAL_SUMMON)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
	-- ② If opponent Special Summons: banish self from GY; equip 1 "E.R.A" Equip Spell from GY to 1 face-up female monster opponent controls
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetCategory(CATEGORY_EQUIP)
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e2:SetProperty(EFFECT_FLAG_DELAY)
	e2:SetCode(EVENT_SPSUMMON_SUCCESS)
	e2:SetRange(LOCATION_GRAVE)
	e2:SetCountLimit(1,id+100000)
	e2:SetCondition(s.eqcon)
	e2:SetCost(aux.bfgcost)
	e2:SetTarget(s.eqtg)
	e2:SetOperation(s.eqop)
	c:RegisterEffect(e2)
end

function s.thfilter(c)
	return c:IsSetCard(SET_DOT_ALC) and c:IsType(TYPE_EQUIP) and c:IsAbleToHand()
end

function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.thfilter,tp,LOCATION_DECK,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK)
end

function s.sendfilter(c)
	return (c:IsLocation(LOCATION_HAND) or c:IsFaceup())
		and isEra(c) and c:IsType(TYPE_EQUIP) and c:IsAbleToGrave()
end

function s.lkfilter(c,e,tp,maxlk)
	return c:IsSetCard(SET_DOT_ALC) and c:IsType(TYPE_LINK) and c:GetLink()<=maxlk
		and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
		and Duel.GetLocationCountFromEx(tp,tp,nil,c)>0
end

function s.activate(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	local g=Duel.SelectMatchingCard(tp,s.thfilter,tp,LOCATION_DECK,0,1,1,nil)
	if #g==0 or Duel.SendtoHand(g,nil,REASON_EFFECT)==0 then return end
	Duel.ConfirmCards(1-tp,g)
	local sendable=Duel.GetMatchingGroup(s.sendfilter,tp,LOCATION_HAND+LOCATION_SZONE,0,nil)
	local maxlk=#sendable
	if maxlk>0 and Duel.IsExistingMatchingCard(s.lkfilter,tp,LOCATION_EXTRA,0,1,nil,e,tp,maxlk)
		and Duel.SelectYesNo(tp,aux.Stringid(id,0)) then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
		local sc=Duel.SelectMatchingCard(tp,s.lkfilter,tp,LOCATION_EXTRA,0,1,1,nil,e,tp,maxlk):GetFirst()
		if not sc then return end
		local need=sc:GetLink()
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
		local sg=sendable:Select(tp,need,need,nil)
		if #sg==need and Duel.SendtoGrave(sg,REASON_EFFECT)==need then
			Duel.SpecialSummon(sc,0,tp,tp,false,false,POS_FACEUP)
		end
	end
end

function s.oppfilter(c,tp)
	return c:GetSummonPlayer()==1-tp
end

function s.eqcon(e,tp,eg,ep,ev,re,r,rp)
	return eg:IsExists(s.oppfilter,1,nil,tp)
end

function s.femtarget(c,eq)
	return c:IsFaceup() and Era.IsFemale(c) and eq:CheckEquipTarget(c)
end

function s.gyeqfilter(c,tp)
	return isEra(c) and c:IsType(TYPE_EQUIP) and not c:IsForbidden()
		and Duel.IsExistingMatchingCard(s.femtarget,tp,0,LOCATION_MZONE,1,nil,c)
end

function s.eqtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then
		return Duel.GetLocationCount(tp,LOCATION_SZONE)>0
			and Duel.IsExistingMatchingCard(s.gyeqfilter,tp,LOCATION_GRAVE,0,1,nil,tp)
	end
	Duel.SetOperationInfo(0,CATEGORY_EQUIP,nil,1,tp,LOCATION_GRAVE)
end

function s.eqop(e,tp,eg,ep,ev,re,r,rp)
	if Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_EQUIP)
	local eq=Duel.SelectMatchingCard(tp,s.gyeqfilter,tp,LOCATION_GRAVE,0,1,1,nil,tp):GetFirst()
	if not eq then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEUP)
	local tc=Duel.SelectMatchingCard(tp,s.femtarget,tp,0,LOCATION_MZONE,1,1,nil,eq):GetFirst()
	if tc and Duel.Equip(tp,eq,tc) then
		local roll=math.random(0,2)
		Era.Trigger(e:GetHandler(),"live_change",tc,roll)
	end
end
