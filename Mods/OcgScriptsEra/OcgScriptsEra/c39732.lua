--39732 ハーピィズチャイルドドラゴン (Harpie's Child Dragon)
local s,id=GetID()
function s.initial_effect(c)
	--① If you do not control a face-up male "Harpie" monster with a higher Level than this card: Tribute self; SS 1 "Harpie's Master Dragon" from Deck
	-- (JP CARDCAN_39732 L70-75 checks 雄性 / Male with Level >= self+1, matching intent to prevent stacking a 2nd Master Dragon.)
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e1:SetType(EFFECT_TYPE_IGNITION)
	e1:SetRange(LOCATION_MZONE)
	e1:SetCountLimit(1,id)
	e1:SetCondition(s.spcon)
	e1:SetCost(s.spcost)
	e1:SetTarget(s.sptg)
	e1:SetOperation(s.spop)
	c:RegisterEffect(e1)
	--② While you control a face-up female "Harpie" monster: cannot be targeted for attacks, and gains 200 ATK per face-up female "Harpie" you control
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_SINGLE)
	e2:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e2:SetRange(LOCATION_MZONE)
	e2:SetCode(EFFECT_CANNOT_BE_BATTLE_TARGET)
	e2:SetCondition(s.fcon)
	e2:SetValue(aux.imval1)
	c:RegisterEffect(e2)
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_SINGLE)
	e3:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e3:SetRange(LOCATION_MZONE)
	e3:SetCode(EFFECT_UPDATE_ATTACK)
	e3:SetCondition(s.fcon)
	e3:SetValue(s.atkval)
	c:RegisterEffect(e3)
end

function s.highmale(c,lv)
	return c:IsFaceup() and c:IsSetCard(SET_HARPIE) and Era.IsMale(c) and c:GetLevel()>lv
end

function s.spcon(e,tp,eg,ep,ev,re,r,rp)
	local lv=e:GetHandler():GetLevel()
	return not Duel.IsExistingMatchingCard(s.highmale,tp,LOCATION_MZONE,0,1,nil,lv)
end

function s.spcost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return e:GetHandler():IsReleasable() end
	Duel.Release(e:GetHandler(),REASON_COST)
end

function s.spfilter(c,e,tp)
	return c:IsCode(39730) and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end

function s.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then
		return Duel.GetMZoneCount(tp,e:GetHandler())>0
			and Duel.IsExistingMatchingCard(s.spfilter,tp,LOCATION_DECK,0,1,nil,e,tp)
	end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_DECK)
end

function s.spop(e,tp,eg,ep,ev,re,r,rp)
	if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local g=Duel.SelectMatchingCard(tp,s.spfilter,tp,LOCATION_DECK,0,1,1,nil,e,tp)
	if #g>0 then
		Duel.SpecialSummon(g,0,tp,tp,false,false,POS_FACEUP)
	end
end

function s.femharpie(c)
	return c:IsFaceup() and c:IsSetCard(SET_HARPIE) and Era.IsFemale(c)
end

function s.fcon(e)
	return Duel.IsExistingMatchingCard(s.femharpie,e:GetHandlerPlayer(),LOCATION_MZONE,0,1,nil)
end

function s.atkval(e,c)
	return Duel.GetMatchingGroupCount(s.femharpie,e:GetHandlerPlayer(),LOCATION_MZONE,0,nil)*200
end
